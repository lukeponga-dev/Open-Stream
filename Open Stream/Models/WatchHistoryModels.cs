// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Collections.Generic;
using Open_Stream.Models;

namespace Open_Stream.Services;

public sealed record PlaybackRange(double Start, double End);

internal sealed record ContinueWatchingPolicy(double MinimumWatchedSeconds = 30,
    double MovieCompletion = 0.95, double EpisodeCompletion = 0.90, double SaveIntervalSeconds = 15)
{
    public static ContinueWatchingPolicy Current { get; set; } = new();
}

internal sealed class WatchHistoryDocument
{
    public int Version { get; set; } = 1;
    public List<WatchProgress> Items { get; set; } = [];
}
