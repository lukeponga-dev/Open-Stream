// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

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
    /// <summary>Stateful local engine scoped to the current player.</summary>
    public LocalTorrentEngine Local { get; }

    /// <summary>Receives engines from the application composition root.</summary>
    internal PlaybackCoordinator(RemotePlaybackEngine remote, IPlaybackEngine direct, LocalTorrentEngine local)
    {
        _remote = remote;
        _direct = direct;
        Local = local;
    }

    /// <summary>Prepares a server-backed source before creating its native media item.</summary>
    public Task<PlaybackRequest> ResolveRemoteAsync(StreamPlaybackRequest request, CancellationToken token) =>
        _remote.ResolveAsync(request, token);

    /// <summary>Validates the prepared server URL with the caller's cancellation token.</summary>
    public Task ProbeRemoteAsync(Uri uri, CancellationToken token) =>
        _remote.ProbeAsync(uri, token);

    /// <summary>Reuses the torrent decoder's media item; otherwise opens the resolved URI.</summary>
    public MediaPlaybackItem CreateItem(PlaybackRequest request, MediaPlaybackItem? localItem) =>
        localItem ?? _direct.CreateItem(request);
}

