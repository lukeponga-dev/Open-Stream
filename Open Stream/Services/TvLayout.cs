// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System;

namespace Open_Stream.Services;
/// <summary>Calculates responsive dimensions and grid sizes for TV and desktop viewports.</summary>
/// <remarks>Values are based on XAML effective pixels, not the physical resolution of the connected display.</remarks>
public static class TvLayout
{
    // Reserve enough space for the results grid alongside the 306px preview.
    public static bool FitsDiscoverPreview(double width, double height) =>
        double.IsFinite(width) && double.IsFinite(height) && width >= 1020 && height >= 490;

    /// <summary>
    /// Get viewport layout.
    /// </summary>
    public static TvViewportLayout GetViewportLayout(double width, double height)
    {
        // XAML supplies effective pixels after display scaling. Never assume that
        // a 1080p/4K TV gives the application that many layout pixels.
        if (!double.IsFinite(width) || width <= 0) width = 960;
        if (!double.IsFinite(height) || height <= 0) height = 540;
        // Keep safe spacing proportional even on large viewports. Backgrounds
        // remain full bleed; this inset protects controls from TV overscan.
        var horizontalInset = Math.Clamp(width * 0.035, 18, 56);
        var verticalInset = Math.Clamp(height * 0.045, 12, 38);
        var gap = width < 900 ? 16 : width < 1400 ? 24 : 32;
        // The application uses a full-width content canvas; preserve a safe
        // overscan margin while allowing the header to reflow before it clips.
        const double sidebarWidth = 0;
        var contentWidth = Math.Max(1, width - horizontalInset * 2 - gap);
        return new TvViewportLayout(horizontalInset, verticalInset, gap, sidebarWidth,
            contentWidth < 1180, width >= 1180);
    }

    public static int DiscoverColumns(double contentWidth) =>
        contentWidth >= 760 ? 3 : contentWidth >= 480 ? 2 : 1;

    // Discover uses a denser poster grid while keeping the home shelves unchanged.
    public static int GetDiscoverGridColumnCount(double viewport)
    {
        if (!double.IsFinite(viewport) || viewport <= 0) viewport = 960;
        int homeColumns = GetHomeGridColumnCount(viewport);
        int extraColumn = viewport >= 476 ? 1 : 0;
        return Math.Clamp(Math.Max(homeColumns + extraColumn, (int)Math.Ceiling(viewport / 185)), 1, 8);
    }

    public static double GetDiscoverGridCardWidth(double viewport)
    {
        if (!double.IsFinite(viewport) || viewport <= 0) viewport = 960;
        // Leave room for the existing focus outline and preserve readable labels.
        return Math.Max(1, Math.Min(185, Math.Min(viewport / GetDiscoverGridColumnCount(viewport),
            GetHomeGridCardWidth(viewport) * 0.9)));
    }

    public static (bool First, bool Last) DiscoverRowEdges(int index, int count, double width)
    {
        if (index < 0 || index >= count) return (false, false);
        int columns = GetDiscoverGridColumnCount(width);
        return (index < columns, index / columns == (count - 1) / columns);
    }

    /// <summary>
    /// Get home grid column count.
    /// </summary>
    public static int GetHomeGridColumnCount(double viewport)
    {
        if (!double.IsFinite(viewport) || viewport <= 0) viewport = 960;
        // Preserve the TV-sized grid, but reduce the column count before posters clip.
        if (viewport >= 1100) return 5;
        if (viewport >= 644) return 4;
        if (viewport >= 476) return 3;
        if (viewport >= 308) return 2;
        return 1;
    }

    /// <summary>
    /// Get home grid card width.
    /// </summary>
    public static double GetHomeGridCardWidth(double viewport)
    {
        if (viewport <= 0 || !double.IsFinite(viewport)) viewport = 960;
        var columns = GetHomeGridColumnCount(viewport);
        const double gap = 28;
        // Do not impose a minimum width that exceeds the available window.
        return Math.Clamp((viewport - gap * (columns - 1)) / columns, 1, 280);
    }

    /// <summary>
    /// Get addon grid layout.
    /// </summary>
    public static AddonGridLayout GetAddonGridLayout(double availableWidth)
    {
        if (!double.IsFinite(availableWidth) || availableWidth <= 0) availableWidth = 360;
        var gridWidth = Math.Min(availableWidth, 690);
        var columns = Math.Max(1, Math.Min(3, (int)Math.Floor(gridWidth / 180)));
        return new AddonGridLayout(gridWidth, columns, Math.Min(220, Math.Max(1, gridWidth / columns - 4)),
            availableWidth < 430, availableWidth < 540);
    }
}

public readonly record struct TvViewportLayout(double HorizontalInset, double VerticalInset,
    double ContentGap, double SidebarWidth, bool StackHeader, bool ShowDetailsPoster);

public readonly record struct AddonGridLayout(double GridWidth, int Columns, double TileWidth,
    bool StackTopActions, bool StackImportActions);
