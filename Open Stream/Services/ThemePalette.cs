// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only

using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;

namespace Open_Stream.Services;

internal static class ThemePalette
{
    // Preserve original colours so toggling contrast restores the user's exact palette.
    private static readonly System.Collections.Generic.Dictionary<SolidColorBrush, Windows.UI.Color> Original = new();
    internal static void SetContrast(bool enabled)
    {
        var palette = Application.Current.Resources.MergedDictionaries[0];
        foreach (var mode in new[] { "Default", "Light" })
        {
            if (palette.ThemeDictionaries[mode] is not ResourceDictionary colors) continue;
            bool light = mode == "Light";
            foreach (var key in new[]{"PrimaryTextBrush","MutedTextBrush","AppBackgroundBrush","PanelBrush","SidebarBrush","SearchBarBrush","SubtleBorderBrush"})
            {
                if (colors[key] is not SolidColorBrush brush) continue;
                if (!Original.ContainsKey(brush)) Original.Add(brush,brush.Color);
                bool ink = key is "PrimaryTextBrush" or "MutedTextBrush" or "SubtleBorderBrush";
                var color = ink == light ? Windows.UI.Colors.Black : Windows.UI.Colors.White;
                if (!enabled) color = Original[brush];
                if (!brush.Color.Equals(color)) brush.Color = color;
            }
        }
    }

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
