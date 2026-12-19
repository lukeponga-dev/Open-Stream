namespace Open_Stream.Services;

/// <summary>
/// Central composition root for playback dependencies. Keeps stateful torrent
/// sessions scoped to a player page rather than shared across navigation.
/// </summary>
internal sealed class PlaybackServices
{
    // These engines do not own per-page torrent state and can be reused.
    private readonly RemotePlaybackEngine _remote = new();
    private readonly IPlaybackEngine _direct = new DirectPlaybackEngine();

    /// <summary>Creates an independent playback scope for each player page.</summary>
    public PlaybackCoordinator CreateCoordinator() =>
        new(_remote, _direct, new LocalTorrentEngine());
}
