// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Open_Stream.Models;

namespace Open_Stream.Services;

internal static class WatchHistoryMerge
{
    // Stremio stores playback offset and duration in milliseconds, not seconds.
    public static WatchProgress? FromRemote(StremioLibraryItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Id) || item.Type is not ("movie" or "series") ||
            (item.Removed && !item.Temp) || item.State is not { } state ||
            state.TimeOffset < 0 || state.Duration < 0)
            return null;

        var videoId = state.VideoId;
        if (string.IsNullOrWhiteSpace(videoId))
        {
            if (item.Type == "series") return null; // Never guess an episode.
            videoId = item.Id;
        }

        // Use actual playback recency, not unrelated library metadata updates, when available.
        var watchedAt = state.LastWatched is { ValueKind: JsonValueKind.String } watched &&
            watched.TryGetDateTimeOffset(out var parsed) ? parsed : (DateTimeOffset?)null;
        if (watchedAt is null && state.TimeOffset == 0) return null;
        var updated = watchedAt ?? item.ModifiedAt;
        if (updated == default) return null;
        if (state.TimeOffset > 0 && (state.Duration <= 0 || state.TimeOffset > state.Duration))
            return null;

        return new WatchProgress(new MetaItem { Id = item.Id, Type = item.Type, Name = item.Name, Poster = item.Poster },
            videoId, state.TimeOffset / 1000d, state.Duration / 1000d, updated);
    }

    public static bool HasPlaybackPosition(WatchProgress progress) =>
        progress.Item is not null && !string.IsNullOrWhiteSpace(progress.Item.Id) &&
        !string.IsNullOrWhiteSpace(progress.VideoId) && !progress.IsCompleted &&
        double.IsFinite(progress.PositionSeconds) && double.IsFinite(progress.DurationSeconds) &&
        progress.DurationSeconds > progress.PositionSeconds &&
        (progress.PositionSeconds > 0 || (progress.PositionSeconds == 0 && progress.WatchedSeconds > 0)) &&
        (progress.WatchedSeconds.HasValue || progress.Percent < 100 *
            (progress.Item.Type == "series" ? ContinueWatchingPolicy.Current.EpisodeCompletion : ContinueWatchingPolicy.Current.MovieCompletion));

    public static bool IsResumable(WatchProgress progress) =>
        HasPlaybackPosition(progress) &&
        (progress.WatchedSeconds ?? progress.PositionSeconds) >= ContinueWatchingPolicy.Current.MinimumWatchedSeconds &&
        progress.PositionSeconds > 0;

    // One video per entry. Newest state wins, including a zero-position completion marker.
    // Prefer the device's state on ties; filtering unfinished items happens after merging.
    public static IReadOnlyList<WatchProgress> Merge(IEnumerable<WatchProgress> local, IEnumerable<WatchProgress> remote) =>
        local.Concat(remote).Where(progress => progress is not null && progress.Item is not null &&
            !string.IsNullOrWhiteSpace(progress.Item.Id) && !string.IsNullOrWhiteSpace(progress.VideoId))
            .GroupBy(progress => (progress.Item.Type, progress.Item.Id, progress.VideoId))
            .Select(group => group.OrderByDescending(progress => progress.UpdatedAt).First())
            .OrderByDescending(progress => progress.UpdatedAt).ToList();
}
