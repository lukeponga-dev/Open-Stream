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
        // Controls created in code must follow the currently selected shell theme.
        if (theme == ElementTheme.Default && Window.Current?.Content is Windows.UI.Xaml.Controls.Frame { Content: ShellPage shell })
            theme = shell.ActualTheme;
        var light = theme == ElementTheme.Light ||
            (theme == ElementTheme.Default && Application.Current.RequestedTheme == ApplicationTheme.Light);
        return (Brush)((ResourceDictionary)dictionary.ThemeDictionaries[light ? "Light" : "Default"])[key];
    }
}
