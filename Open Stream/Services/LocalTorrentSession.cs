// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using Windows.Media.Playback;
using MonoTorrent;
using MonoTorrent.Client;
using Open_Stream.Models;
using Windows.Media.Core;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Open_Stream.Services;
// Manages a local torrent playback session and its temporary media resources.
internal sealed class LocalTorrentSession
{
    private readonly string _directory = Path.Combine(ApplicationData.Current.TemporaryFolder.Path,
        "torrent-playback", Guid.NewGuid().ToString("N"));
    private ClientEngine? _engine;
    // Xbox temporary storage is constrained, so its cap overrides the
    // user's cache-size setting; desktop honours the setting.
    private readonly long StorageLimit = Windows.System.Profile.AnalyticsInfo.VersionInfo.DeviceFamily == "Windows.Xbox"
        ? 128L * 1024 * 1024 : PrototypeSettings.GetStreamingCacheBytes();
    private BoundedTorrentPieceWriter? _writer;
    private FFmpegInteropX.FFmpegMediaSource? _ffmpeg;
    private TorrentManager? _manager;
    private readonly CancellationTokenSource _peerMonitorStop = new();
    private Task? _peerMonitor;
    private int _connectedSeeders;
    public int ResumeTarget(TimeSpan duration, double rate = 1) => _stream is { } stream
        ? AdaptiveTorrentBuffer.ResumeTarget(stream.Length, duration, stream.Capacity, rate) : 0;
    public bool HasPlaybackBuffer(int target) => _stream is { } stream &&
        AdaptiveTorrentBuffer.IsReady(stream.Available, target, stream.EndOfInput);
    public long BufferedBytes => _stream?.Available ?? 0;
    public string? FatalError => _manager?.Error is { } e
        ? $"{e.Reason} 0x{e.Exception.HResult:X8}: {e.Exception.Message}" : null;
    public string? PlaybackError => FatalError ?? _stream?.ReadError;
    public string Container { get; private set; } = "";
    public string ProgressText
    {
        get
        {
            var manager = _manager;
            if (manager is null) return "Starting torrent engine";
            var stage = !manager.HasMetadata ? "Finding metadata" : _stream is null
                ? (Container.Length == 0 ? "Selecting video" : "Reading video index") : $"{_stream.Available / (double)MiB:F1} MiB buffered";
            return $"{stage} | {manager.OpenConnections} connected ({Volatile.Read(ref _connectedSeeders)} seeders) | {manager.Monitor.DownloadRate / 1024:N0} KiB/s | {(_writer?.ReservedBytes ?? 0) / MiB:N0}/{StorageLimit / MiB:N0} MiB cache";
        }
    }
    private TorrentReadAheadStream? _stream;
    private const int MiB = 1024 * 1024;
    private int _startupBytes;
    public double? StartupPercent => _stream is null || _startupBytes == 0 ? null
        : Math.Min(100, 100.0 * _stream.Available / _startupBytes);
    private IRandomAccessStream? _reader;
    public Uri MagnetUri { get; private set; } = null!;

    /// <summary>Prepares the selected torrent file and a seekable native playback item.</summary>
    public async Task<MediaPlaybackItem> OpenAsync(StreamItem item, CancellationToken token)
    {
        var url = string.IsNullOrWhiteSpace(item.Url) ? item.ExternalUrl : item.Url;
        var magnet = url?.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase) == true
            ? url : "magnet:?xt=urn:btih:" + Uri.EscapeDataString(item.InfoHash?.Trim() ?? "");
        // Append valid tracker URLs from both source lists to the magnet.
        foreach (var source in item.Announce.Concat(item.Sources).Distinct())
        {
            var tracker = source.StartsWith("tracker:", StringComparison.OrdinalIgnoreCase) ? source[8..] : source;
            if (Uri.TryCreate(tracker, UriKind.Absolute, out var uri) && uri.Scheme is "udp" or "http" or "https")
                magnet += "&tr=" + Uri.EscapeDataString(uri.AbsoluteUri);
        }
        if (!MagnetLink.TryParse(magnet, out var link))
            throw new InvalidDataException("This source has an invalid magnet link or torrent hash");
        token.ThrowIfCancellationRequested();
        MagnetUri = new Uri(magnet);
        CleanupAbandonedSessions(Path.GetDirectoryName(_directory)!);
        Directory.CreateDirectory(_directory);
        var profile = PrototypeSettings.GetTorrentProfile();
        _writer = new BoundedTorrentPieceWriter(Path.Combine(_directory, "pieces"), StorageLimit);
        int connectionLimit = profile switch { "Fast start" => 100, "Data saver" => 24, _ => 70 };
        _engine = new ClientEngine(new EngineSettingsBuilder {
            CacheDirectory = Path.Combine(_directory, "metadata"),
            AllowPortForwarding = false,
            AutoSaveLoadFastResume = false,
            MaximumConnections = connectionLimit,
            MaximumHalfOpenConnections = profile switch { "Fast start" => 24, "Data saver" => 8, _ => 16 },
            StaleRequestTimeout = TimeSpan.FromSeconds(30),
            WebSeedConnectionTimeout = TimeSpan.FromSeconds(15),
            DhtEndPoint = new System.Net.IPEndPoint(System.Net.IPAddress.Any, 0),
            MaximumOpenFiles = 12,
            // LocalStream reads directly from disk. Keep read-ahead but bypass queued cache writes.
            DiskCacheBytes = 0
        }.ToSettings(), Factories.Default.WithPieceWriterCreator(_ => _writer!));
        var manager = _manager = await _engine.AddStreamingAsync(link, Path.Combine(_directory, "media"),
            new TorrentSettingsBuilder { MaximumConnections = connectionLimit, AllowDht = true, AllowPeerExchange = true }.ToSettings());
        token.ThrowIfCancellationRequested();
        // Metadata only until the selected video and bounded piece window are known.
        await manager.ChangePickerAsync(new WindowPieceRequester(0, -1));
        await manager.StartAsync();
        _peerMonitor = Task.Run(() => MonitorPeersAsync(manager, _peerMonitorStop.Token));

        await WaitForMetadataOrErrorAsync(manager, token);
        var files = manager.Files;
        // Use a nonnegative file index, or select the largest recognized file matching the optional filter.
        var file = item.FileIndex is int index && index >= 0
            ? files.ElementAtOrDefault(index)
            : files.Where(f => ContentType(f.Path) != null &&
                (string.IsNullOrEmpty(item.FileMustInclude) || f.Path.Contains(item.FileMustInclude, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(f => f.Length).FirstOrDefault();
        if (file is null) throw new InvalidDataException("The requested video is missing from this torrent");
        // Disable unrelated files before opening the bounded streaming window.
        foreach (var other in files.Where(f => f != file))
        {
            token.ThrowIfCancellationRequested();
            await manager.SetFilePriorityAsync(other, Priority.DoNotDownload);
        }
        Container = Path.GetExtension(file.Path).ToLowerInvariant();
        // Keep headroom for pinned index pieces outside the media window.
        var windowBytes = StorageLimit > 128L * MiB
            ? (int)Math.Min(1792L * MiB, StorageLimit - 256L * MiB)
            : WindowedTorrentStream.DefaultWindowBytes;
        // Keep container index pieces accessible while limiting the active media window.
        var raw = new WindowedTorrentStream(manager, file, _writer, windowBytes, pinIndexes: true);
        var (initial, capacity) = profile switch
        {
            "Fast start" => (2, 24),
            "Data saver" => (1, 16),
            _ => (2, 32)
        };
        // Never wait for a startup buffer larger than the selected file.
        _startupBytes = (int)Math.Min(file.Length, initial * MiB);
        try
        {
            _stream = await TorrentReadAheadStream.OpenVideoAsync(raw, capacity * MiB, token,
                indexReady: manager.Bitfield[file.EndPieceIndex]);
            await _stream.PrimeAsync(_startupBytes, token);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && manager.Error is not null)
        {
            var error = manager.Error!;
            throw new IOException($"Torrent {error.Reason} (0x{error.Exception.HResult:X8})", ex);
        }
        token.ThrowIfCancellationRequested();
        _reader = _stream.AsRandomAccessStream();
        // Use FFmpegInteropX for these containers; other video types use the native pipeline.
        if (Container is ".mkv" or ".avi" or ".webm" or ".ts" or ".m2ts")
        {
            // Decode audio in FFmpeg and downmix to stereo for typical TV/HDMI outputs.
            var config = new FFmpegInteropX.MediaSourceConfig();
            config.Audio.SystemDecoderAAC = false;
            config.Audio.SystemDecoderMP3 = false;
            config.Audio.DownmixAudioStreamsToStereo = true;
            _ffmpeg = await FFmpegInteropX.FFmpegMediaSource.CreateFromStreamAsync(_reader, config).AsTask(token);
            return _ffmpeg.CreateMediaPlaybackItem();
        }
        return new MediaPlaybackItem(MediaSource.CreateFromStream(_reader, ContentType(file.Path) ?? "application/octet-stream"));
    }

    private async Task MonitorPeersAsync(TorrentManager manager, CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                var peers = await manager.GetPeersAsync().ConfigureAwait(false);
                Volatile.Write(ref _connectedSeeders, peers.Count(p => p.IsSeeder));
                // Respect the library's announce rate limit and private torrents.
                if (manager.HasMetadata && manager.Torrent?.IsPrivate == false &&
                    manager.State == TorrentState.Downloading && manager.OpenConnections < 8)
                    await manager.DhtAnnounceAsync().ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromSeconds(3), token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { DiagnosticsService.Current.Error("torrent-peer-monitor", ex.Message); }
    }

    private static int _cleaned;
    private static void CleanupAbandonedSessions(string root)
    {
        if (Interlocked.Exchange(ref _cleaned, 1) != 0 || !Directory.Exists(root)) return;
        // Only delete old, app-created session directories. Never touch other temp files.
        try
        {
            foreach (var path in Directory.EnumerateDirectories(root))
            {
                if (!Guid.TryParseExact(Path.GetFileName(path), "N", out _) ||
                    Directory.GetLastWriteTimeUtc(path) > DateTime.UtcNow.AddDays(-1)) continue;
                try { Directory.Delete(path, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) { DiagnosticsService.Current.Error("torrent-cleanup", ex.Message); }
    }

    /// <summary>Waits for metadata while polling engine faults and observing caller cancellation.</summary>
    private static async Task WaitForMetadataOrErrorAsync(TorrentManager manager, CancellationToken token)
    {
        var metadata = manager.WaitForMetadataAsync(token);
        while (!metadata.IsCompleted)
        {
            await Task.WhenAny(metadata, Task.Delay(500, token));
            token.ThrowIfCancellationRequested();
            if (manager.Error is { } error)
                throw new IOException($"Torrent {error.Reason} (0x{error.Exception.HResult:X8})", error.Exception);
        }
        await metadata;
    }

    private static string? ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch {
        ".mp4" or ".m4v" or ".mov" => "video/mp4",
        ".mkv" => "video/x-matroska", ".webm" => "video/webm",
        ".avi" => "video/x-msvideo", ".ts" or ".m2ts" => "video/mp2t",
        _ => null
    };

    /// <summary>Stops monitoring, releases decoder and stream resources, then clears the session cache.</summary>
    public async Task CloseAsync()
    {
        try
        {
            _peerMonitorStop.Cancel();
            if (_peerMonitor is not null) await _peerMonitor;
            _manager = null;
            _ffmpeg?.Dispose();
            
            // Release the decoder's reader before awaiting the read-ahead pump's termination.
            _reader?.Dispose();
            if (_stream is not null) await _stream.DisposeAsync();
            if (_engine is not null) await _engine.StopAllAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception error) { DiagnosticsService.Current.Error("torrent", error.Message); }
        finally
        {
            try
            {
                _engine?.Dispose();
                _writer?.Dispose();
                _peerMonitorStop.Dispose();
                if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
            }
            catch (Exception error) { DiagnosticsService.Current.Error("torrent", error.Message); }
        }
    }
}
