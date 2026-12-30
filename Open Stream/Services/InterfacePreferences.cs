// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;

namespace Open_Stream.Services;

/// <summary>Validates saved interface options and computes a reflowable zoom viewport.</summary>
public static class InterfacePreferences
{
    // Shared rules for navigation, track matching and sorting provider metadata.
    public static string? NextEpisode(string[] episodes, string id)
    {
        int current = Array.IndexOf(episodes,id);
        return current >= 0 && current + 1 < episodes.Length ? episodes[current + 1] : null;
    }

    public static double Rating(string? value) =>
        double.TryParse(value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var score)
        && score is >= 0 and <= 10 ? score : -1;

    public static int Year(string? value) =>
        value is { Length: >= 4 } && int.TryParse(value.Substring(0,4),out var year) ? year : 0;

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