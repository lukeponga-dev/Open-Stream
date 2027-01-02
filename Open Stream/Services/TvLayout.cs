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
    // Apply overscan to the full, zoom-adjusted viewport before reserving the rail.
    public static (double Horizontal, double Vertical) XboxInsets(double width, double height) =>
        (Math.Ceiling(width * 0.05), Math.Ceiling(height * 0.05));

    public static (double ButtonHeight, double Spacing) XboxRailLayout(double safeHeight, int count)
    {
        // At high zoom the rail scrolls, keeping each target at least 44 pixels tall.
        var available = safeHeight - 44;
        var height = Math.Clamp(Math.Floor((available - (count - 1) * 6) / count), 44, 56);
        var spacing = Math.Clamp((available - count * height) / (count - 1), 6, 14);
        return (height, spacing);
    }

    // Keep desktop rail targets reachable on short windows before the rail scrolls.
    public static (double ButtonHeight, double Spacing) DesktopRailLayout(double safeHeight, int count)
    {
        if (count <= 0) return (54, 12);
        if (!double.IsFinite(safeHeight) || safeHeight <= 0) safeHeight = 540;
        const double preferredHeight = 54;
        const double preferredSpacing = 12;
        var preferred = count * preferredHeight + (count - 1) * preferredSpacing;
        if (preferred <= safeHeight) return (preferredHeight, preferredSpacing);
        // Prefer 6px gaps, then tighten to 4px so eight 44px targets still fit
        // before the rail has to scroll on a short window.
        foreach (var compactSpacing in new[] { 6d, 4d })
        {
            var height = Math.Clamp(Math.Floor((safeHeight - (count - 1) * compactSpacing) / count), 44, preferredHeight);
            if (count * height + (count - 1) * compactSpacing <= safeHeight || compactSpacing == 4)
                return (height, compactSpacing);
        }
        return (44, 4);
    }

    // Keep an integral number of landscape cards visible, including their focus borders.
    public static double XboxShelfWidth(double width)
    {
        if (!double.IsFinite(width) || width <= 0) return 180;
        var columns = Math.Clamp((int)(width / 180), 1, 5);
        return Math.Min(350, width / columns);
    }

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

    // Title details stay cinematic: poster on wide screens, stacked actions when narrow.
    // Series keep a shorter hero so the title, seasons and episode shelf remain on the first TV screen.
    public static DetailsHeroLayout GetDetailsHeroLayout(double width, double height, bool series = false)
    {
        if (!double.IsFinite(width) || width <= 0) width = 960;
        if (!double.IsFinite(height) || height <= 0) height = 540;
        var showPoster = width >= 980 && height >= 520;
        var titleSize = Math.Clamp(width * 0.034, 28, 46);
        var stackActions = width < 620;
        var compact = series || height < 640;
        var posterWidth = compact ? 156 : 188;
        var posterHeight = compact ? 234 : 282;
        var synopsisLines = compact ? 2 : 3;
        var copyWidth = Math.Clamp(width * (showPoster ? 0.58 : 0.72), 280, 780);
        return new DetailsHeroLayout(showPoster, titleSize, stackActions, posterWidth, posterHeight, synopsisLines, copyWidth);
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

public readonly record struct DetailsHeroLayout(bool ShowPoster, double TitleSize, bool StackActions,
    double PosterWidth, double PosterHeight, int SynopsisLines, double CopyWidth);

public readonly record struct AddonGridLayout(double GridWidth, int Columns, double TileWidth,
    bool StackTopActions, bool StackImportActions);
