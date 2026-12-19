using Open_Stream.Models;
using Windows.Media.Playback;

namespace Open_Stream.Services;

internal sealed class LocalTorrentEngine
{
    public LocalTorrentSession? Active { get; private set; }
    public LocalTorrentSession? Preparing { get; private set; }

    public async Task<(PlaybackRequest Request, MediaPlaybackItem Item)> OpenAsync(
        StreamPlaybackRequest pending, CancellationToken token)
    {
        var session = new LocalTorrentSession();
        try
        {
            Preparing = session;
            var item = await session.OpenAsync(pending.Stream, token);
            token.ThrowIfCancellationRequested();
            var request = new PlaybackRequest(session.MagnetUri, pending.Title,
                pending.Stream.Provider, pending.Item, pending.VideoId);
            Active = session;
            return (request, item);
        }
        catch
        {
            await session.CloseAsync();
            throw;
        }
        finally
        {
            if (ReferenceEquals(Preparing, session)) Preparing = null;
        }
    }

    public async Task CloseAsync()
    {
        var session = Active;
        Active = null;
        if (session is not null) await session.CloseAsync();
    }
}
