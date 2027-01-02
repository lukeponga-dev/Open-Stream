// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System;
using System.ComponentModel;
using Windows.UI;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace Open_Stream.Models;

public sealed class SeasonOption : INotifyPropertyChanged
{
    private bool _isSelected;
    public int Number { get; }
    public string Label { get; }
    public Brush PillBackground { get; private set; } = Services.ThemePalette.Brush("PanelBrush");
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Create a season selector entry with its number and display label.
    /// </summary>
    public SeasonOption(int number, string label) { Number = number; Label = label; }

    /// <summary>
    /// Set selected.
    /// </summary>
    public void SetSelected(bool selected)
    {
        if (_isSelected == selected) return;
        _isSelected = selected;
        RefreshPalette(Windows.UI.Xaml.ElementTheme.Default);
    }

    /// <summary>Refresh the season selection when the theme changes.</summary>
    public void RefreshPalette(Windows.UI.Xaml.ElementTheme theme)
    {
        PillBackground = _isSelected
            ? Services.ThemePalette.Brush("AccentSoftBrush", theme)
            : Services.ThemePalette.Brush("PanelBrush", theme);
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PillBackground)));
    }
}

public sealed class EpisodeOption
{
    /// <summary>
    /// Create an episode selector entry with artwork fallback and playback progress.
    /// </summary>
    public EpisodeOption(VideoItem video, Uri? fallbackThumbnail, double progress)
    {
        Video = video;
        Progress = progress;
        var thumbnail = Uri.TryCreate(video.Thumbnail, UriKind.Absolute, out var uri)
            ? uri : fallbackThumbnail;
        ThumbnailImage = thumbnail is null ? null : new BitmapImage { DecodePixelWidth = 320, UriSource = thumbnail };
    }

    public double Progress { get; }
    public Windows.UI.Xaml.Visibility ProgressVisibility => Progress > 0 ? Windows.UI.Xaml.Visibility.Visible : Windows.UI.Xaml.Visibility.Collapsed;
    public VideoItem Video { get; }
    public BitmapImage? ThumbnailImage { get; }
    public string EpisodeBadge => Video.EpisodeBadge;
    public string EpisodeRuntimeText => Video.EpisodeRuntimeText;
    public string EpisodeCardTitle => Video.EpisodeCardTitle;
    public string EpisodeOverview => Video.EpisodeOverview;
}
