// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;

namespace Open_Stream.Services;

/// <summary>Validates saved interface options and computes a reflowable zoom viewport.</summary>
public static class InterfacePreferences
{
    public static string NormalizeTheme(string? theme) =>
        theme is "Light" or "Dark" ? theme : "System";

    public static int NormalizeZoom(int zoom) =>
        zoom is 75 or 100 or 125 or 150 or 175 ? zoom : 100;

    // Scale the layout viewport before rendering, so controls reflow rather than clip.
    public static (double Width, double Height) LayoutViewport(double width, double height, int zoom)
    {
        double scale = NormalizeZoom(zoom) / 100.0;
        return (Math.Max(1, width) / scale, Math.Max(1, height) / scale);
    }

    public static bool IncludesCatalog(ISet<string>? selected, string key) =>
        selected is null || selected.Contains(key);
}