using Open_Stream.Models;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace Open_Stream.Services;

/// <summary>Creates a native media item for a resolved playback request.</summary>
internal interface IPlaybackEngine
{
    MediaPlaybackItem CreateItem(PlaybackRequest request);
}

/// <summary>Creates native playback items for directly accessible media.</summary>
internal sealed class DirectPlaybackEngine : IPlaybackEngine
{
    public MediaPlaybackItem CreateItem(PlaybackRequest request) =>
        new(MediaSource.CreateFromUri(request.Uri));
}

/// <summary>Coordinates source resolution and media creation within a player scope.</summary>
internal sealed class PlaybackCoordinator
{
    private readonly RemotePlaybackEngine _remote;
    private readonly IPlaybackEngine _direct;
    public LocalTorrentEngine Local { get; }

    internal PlaybackCoordinator(RemotePlaybackEngine remote, IPlaybackEngine direct, LocalTorrentEngine local)
    {
        _remote = remote;
        _direct = direct;
        Local = local;
    }

    public Task<PlaybackRequest> ResolveRemoteAsync(StreamPlaybackRequest request, CancellationToken token) =>
        _remote.ResolveAsync(request, token);

    public Task ProbeRemoteAsync(Uri uri, CancellationToken token) =>
        _remote.ProbeAsync(uri, token);

    public MediaPlaybackItem CreateItem(PlaybackRequest request, MediaPlaybackItem? localItem) =>
        localItem ?? _direct.CreateItem(request);
}

