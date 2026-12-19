// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using Open_Stream.Models;
using Windows.Media.Playback;

namespace Open_Stream.Services;

/// <summary>Owns the local torrent lifecycle for a single player scope.</summary>
/// <remarks>Preparing exposes startup diagnostics; Active owns the session after preparation succeeds.</remarks>
internal sealed class LocalTorrentEngine
{
    public LocalTorrentSession? Active { get; private set; }
    public LocalTorrentSession? Preparing { get; private set; }

    /// <summary>Prepares the torrent and returns its native media item and navigation identity.</summary>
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
            // Publish the active session only after the final cancellation check.
            Active = session;
            return (request, item);
        }
        catch
        {
            // A partially initialized session can already own files, peers and decoder resources.
            await session.CloseAsync();
            throw;
        }
        finally
        {
            // Do not clear a preparing session belonging to a newer request.
            if (ReferenceEquals(Preparing, session)) Preparing = null;
        }
    }

    /// <summary>Detaches the active session before awaiting its cleanup.</summary>
    public async Task CloseAsync()
    {
        var session = Active;
        Active = null;
        if (session is not null) await session.CloseAsync();
    }
}
