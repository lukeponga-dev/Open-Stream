using MonoTorrent;
using MonoTorrent.Client;
using Open_Stream.Models;
using Windows.Media.Core;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Open_Stream.Services;

internal sealed class LocalTorrentSession
{
    private readonly string _directory = Path.Combine(ApplicationData.Current.TemporaryFolder.Path,
        "torrent-playback", Guid.NewGuid().ToString("N"));
    private ClientEngine? _engine;
    private Stream? _stream;
    private IRandomAccessStream? _reader;
    public Uri MagnetUri { get; private set; } = null!;

    public async Task<MediaSource> OpenAsync(StreamItem item, CancellationToken token)
    {
        var url = string.IsNullOrWhiteSpace(item.Url) ? item.ExternalUrl : item.Url;
        var magnet = url?.StartsWith("magnet:?", StringComparison.OrdinalIgnoreCase) == true
            ? url : "magnet:?xt=urn:btih:" + Uri.EscapeDataString(item.InfoHash?.Trim() ?? "");
        foreach (var source in item.Announce.Concat(item.Sources).Distinct())
        {
            var tracker = source.StartsWith("tracker:", StringComparison.OrdinalIgnoreCase) ? source[8..] : source;
            if (Uri.TryCreate(tracker, UriKind.Absolute, out var uri) && uri.Scheme is "udp" or "http" or "https")
                magnet += "&tr=" + Uri.EscapeDataString(uri.AbsoluteUri);
        }
        var link = MagnetLink.Parse(magnet);
        MagnetUri = new Uri(magnet);
        Directory.CreateDirectory(_directory);
        _engine = new ClientEngine(new EngineSettingsBuilder {
            CacheDirectory = Path.Combine(_directory, "metadata"), AllowPortForwarding = false
        }.ToSettings());
        var manager = await _engine.AddStreamingAsync(link, Path.Combine(_directory, "media"));
        token.ThrowIfCancellationRequested();
        await manager.StartAsync();
        await manager.WaitForMetadataAsync(token);
        var files = manager.Files;
        var file = item.FileIndex is int index
            ? files.ElementAtOrDefault(index)
            : files.Where(f => ContentType(f.Path) != null &&
                (string.IsNullOrEmpty(item.FileMustInclude) || f.Path.Contains(item.FileMustInclude, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(f => f.Length).FirstOrDefault();
        if (file is null) throw new InvalidDataException("The requested video is missing from this torrent");
        foreach (var other in files.Where(f => f != file))
            await manager.SetFilePriorityAsync(other, Priority.DoNotDownload);
        _stream = await manager.StreamProvider!.CreateStreamAsync(file, true, token);
        _reader = _stream.AsRandomAccessStream();
        return MediaSource.CreateFromStream(_reader, ContentType(file.Path) ?? "application/octet-stream");
    }

    private static string? ContentType(string path) => Path.GetExtension(path).ToLowerInvariant() switch {
        ".mp4" or ".m4v" or ".mov" => "video/mp4",
        ".mkv" => "video/x-matroska", ".webm" => "video/webm",
        ".avi" => "video/x-msvideo", ".ts" or ".m2ts" => "video/mp2t",
        _ => null
    };

    public async Task CloseAsync()
    {
        try
        {
            _reader?.Dispose();
            _stream?.Dispose();
            if (_engine is not null) await _engine.StopAllAsync(TimeSpan.FromSeconds(2));
        }
        catch (Exception error) { DiagnosticsService.Current.Error("torrent", error.Message); }
        finally
        {
            try
            {
                _engine?.Dispose();
                if (Directory.Exists(_directory)) Directory.Delete(_directory, recursive: true);
            }
            catch (Exception error) { DiagnosticsService.Current.Error("torrent", error.Message); }
        }
    }
}
