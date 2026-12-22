// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only

namespace Open_Stream.Services;

internal static class AudioTrackSelection
{
    /// <summary>Repair only an invalid selection; never override a valid user-selected track.</summary>
    internal static int? FallbackIndex(int count, int selectedIndex) =>
        count > 0 && (selectedIndex < 0 || selectedIndex >= count) ? 0 : null;
}