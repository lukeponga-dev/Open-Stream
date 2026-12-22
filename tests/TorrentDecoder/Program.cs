// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using MonoTorrent;
using MonoTorrent.Client;
using System.Net;
using Open_Stream.Services;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Storage;
using Windows.UI;
var root = Directory.CreateTempSubdirectory("OpenStreamDecoder-").FullName;
try { await TestDecoder(root, args.FirstOrDefault()); }
finally { Directory.Delete(root, true); }

static async Task TestDecoder(string root, string? mkv)
{
    var folder = await StorageFolder.GetFolderFromPathAsync(root);
    if (mkv != null) File.Copy(mkv, Path.Combine(root, "probe.mkv"));
    var target = await folder.CreateFileAsync(mkv == null ? "probe.mp4" : "probe.mkv", CreationCollisionOption.OpenIfExists);
    if (new FileInfo(target.Path).Length == 0)
    {
        var comp = new MediaComposition();
        for (int i = 0; i < 30; i++) comp.Clips.Add(MediaClip.CreateFromColor(Color.FromArgb(255, 4, (byte)(8 * i), 75), TimeSpan.FromSeconds(0.3)));
        Console.WriteLine(await comp.RenderToFileAsync(target, MediaTrimmingPreference.Precise, MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p)));
    }
    Console.WriteLine(new FileInfo(target.Path).Length);
    var torrent = Torrent.Load(await new TorrentCreator().CreateAsync(new TorrentFileSource(target.Path)));
    var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
    listener.Start();
    int port = ((IPEndPoint)listener.LocalEndpoint).Port;
    listener.Stop();
    using var engine = new ClientEngine(new EngineSettingsBuilder
    {
        CacheDirectory = Path.Combine(root, "cache"),
        AllowPortForwarding = false,
        AllowLocalPeerDiscovery = false,
        DhtEndPoint = null,
        ListenEndPoints = new Dictionary<string, IPEndPoint> { ["ipv4"] = new IPEndPoint(IPAddress.Loopback, port) },
        DiskCacheBytes = 0
    }.ToSettings());
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
    var manager = await engine.AddStreamingAsync(torrent, root);
    await manager.HashCheckAsync(false).WaitAsync(deadline.Token);
    await manager.StartAsync();
    await manager.WaitForMetadataAsync(deadline.Token);
    Console.WriteLine($"Verified {manager.Progress}%");
    // Decode a real video downloaded from a loopback peer, not a complete
    // file read through MonoTorrent's disk writer.
    using var writer = new BoundedTorrentPieceWriter(Path.Combine(root, "leecher-pages"), 128 * 1024 * 1024);
    using var leecherEngine = new ClientEngine(new EngineSettingsBuilder
    {
        CacheDirectory = Path.Combine(root, "leecher-cache"),
        AllowPortForwarding = false,
        AllowLocalPeerDiscovery = false,
        DhtEndPoint = null,
        ListenEndPoints = new Dictionary<string, IPEndPoint>(),
        DiskCacheBytes = 0
    }.ToSettings(), Factories.Default.WithPieceWriterCreator(_ => writer));
    var leecher = await leecherEngine.AddStreamingAsync(torrent, Path.Combine(root, "leecher-media"));
    await leecher.ChangePickerAsync(new WindowPieceRequester(0, -1));
    await leecher.StartAsync();
    await leecher.AddPeerAsync(new PeerInfo(new Uri($"ipv4://127.0.0.1:{port}")));
    while (leecher.OpenConnections == 0) await Task.Delay(100, deadline.Token);
    var raw = new WindowedTorrentStream(leecher, leecher.Files[0], writer, pinIndexes: true);
    await using var data = await TorrentReadAheadStream.OpenVideoAsync(raw, 4 * 1024 * 1024, deadline.Token, indexReady: false);
    await data.PrimeAsync(2 * 1024 * 1024, deadline.Token);
    if (writer.ReservedBytes == 0) throw new InvalidOperationException("No P2P media received");
    Console.WriteLine($"P2P initial buffer: {data.Available} bytes");
    using var reader = data.AsRandomAccessStream();
    using var source = MediaSource.CreateFromStream(reader, mkv == null ? "video/mp4" : "video/x-matroska");
    using var player = new MediaPlayer { AutoPlay = false, IsMuted = true };
    var done = new TaskCompletionSource<string>();
    player.MediaOpened += (s, e) => done.TrySetResult("Opened " + s.PlaybackSession.NaturalDuration);
    player.MediaFailed += (s, e) => done.TrySetResult($"Failed {e.Error} {e.ExtendedErrorCode?.HResult:X8} {e.ErrorMessage}");
    var ended = new TaskCompletionSource<string>();
    player.MediaEnded += (s, e) => ended.TrySetResult("Finished");
    player.MediaFailed += (s, e) => ended.TrySetResult($"Playback failed {e.ErrorMessage}");
    player.Source = new MediaPlaybackItem(source);
    var opened = await done.Task.WaitAsync(TimeSpan.FromSeconds(20));
    Console.WriteLine(opened);
    if (!opened.StartsWith("Opened")) throw new InvalidOperationException(opened);
    player.Play();
    await Task.Delay(1800);
    Console.WriteLine("Playing " + player.PlaybackSession.Position);
    // Seek near the end of longer clips; short clips can finish naturally.
    var seekPosition = player.PlaybackSession.NaturalDuration - TimeSpan.FromSeconds(3);
    if (seekPosition > TimeSpan.Zero && !ended.Task.IsCompleted)
    {
        player.PlaybackSession.Position = seekPosition;
    }
    var result = await ended.Task.WaitAsync(TimeSpan.FromSeconds(20));
    if (result != "Finished") throw new InvalidOperationException(result);
    Console.WriteLine(result);
    player.Source = null;
    await data.DisposeAsync();
    await leecherEngine.StopAllAsync(TimeSpan.FromSeconds(2));
    await engine.StopAllAsync(TimeSpan.FromSeconds(2));
}
