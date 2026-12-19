// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

namespace Open_Stream.Services;

// Use average encoded bytes per second (container + tracks), not advertised
// seed counts. Bound targets to the RAM ring rather than the disk quota.
internal static class AdaptiveTorrentBuffer
{
    internal const int MiB = 1024 * 1024;

    internal static int ResumeTarget(long length, TimeSpan duration, int capacity, double playbackRate = 1)
    {
        if (capacity <= 0 || length <= 0) return 0;
        double rate = duration.TotalSeconds > 0 && double.IsFinite(duration.TotalSeconds)
            ? length / duration.TotalSeconds : 512 * 1024;
        // Target twelve seconds of media, with a 4 MiB floor and 75% ring cap.
        int ceiling = Math.Max(1, capacity * 3 / 4);
        int floor = Math.Min(4 * MiB, ceiling);
        double desired = 12 * rate * Math.Clamp(playbackRate, 0.5, 3);
        return (int)Math.Min(length, Math.Clamp(desired, floor, ceiling));
    }

    internal static bool IsReady(long available, int target, bool endOfInput) =>
        endOfInput || available >= target;
}
