// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only

using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Open_Stream.Services;

internal static class ThemePalette
{
    /// <summary>Resolve the current application palette for controls created in code.</summary>
    internal static Brush Brush(string key, ElementTheme theme = ElementTheme.Default)
    {
        var dictionary = Application.Current.Resources.MergedDictionaries[0];
        var light = theme == ElementTheme.Light ||
            (theme == ElementTheme.Default && Application.Current.RequestedTheme == ApplicationTheme.Light);
        return (Brush)((ResourceDictionary)dictionary.ThemeDictionaries[light ? "Light" : "Default"])[key];
    }
}
