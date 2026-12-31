// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using Open_Stream.Models;
using Open_Stream.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Media.Imaging;

namespace Open_Stream.Controls;

public sealed partial class PosterCard : UserControl
{
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(
        nameof(Item), typeof(MetaItem), typeof(PosterCard), new PropertyMetadata(null, ItemChanged));
    private Storyboard? _animation;
    private bool _isFeatured;
    public bool IsLandscape { get; set; }
    public bool IsPosterFocused { get; private set; }

    public MetaItem? Item
    {
        get => (MetaItem?)GetValue(ItemProperty);
        set => SetValue(ItemProperty, value);
    }

    /// <summary>
    /// Initialize the reusable media poster control.
    /// </summary>
    public PosterCard()
    {
        InitializeComponent();
        // Delay image allocation until the virtualized card is actually displayed.
        Loaded += (_, _) =>
        {
            if (IsLandscape) SetCardWidth(Width);
            RefreshArtwork(this);
        };
        Unloaded += (_, _) => { SetFocused(false); Artwork.Background = null; };
        ActualThemeChanged += (_, _) =>
        {
            // Preserve provider artwork when refreshing the fallback palette.
            if (IsLandscape) SetCardWidth(Width);
            if (Artwork.Background is not ImageBrush)
                Artwork.Background = ThemePalette.Brush(Item?.WatchProgress is not null ? "PosterFallbackBrush" : "PanelBrush", ActualTheme);
        };
    }

    /// <summary>
    /// Item changed.
    /// </summary>
    private static void ItemChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var card = (PosterCard)sender;
        var item = card.Item;
        card.TitleText.Text = item?.Name ?? "";
        card.TypeText.Text = item?.Type == "series" ? "Series · Open for streams" : "Movie · Open for streams";
        card.FallbackTitle.Text = item?.Name ?? "";
        card.FallbackTitle.Visibility = Visibility.Visible;
        card.Artwork.Background = ThemePalette.Brush(
            item?.WatchProgress is not null ? "PosterFallbackBrush" : "PanelBrush", card.ActualTheme);
        if (card.IsLoaded) RefreshArtwork(card);
        card.SetDetails(item);
        card.WatchProgressBar.Visibility = item?.WatchProgress is null ? Visibility.Collapsed : Visibility.Visible;
        card.WatchedBadge.Visibility = item?.IsWatched == true ? Visibility.Visible : Visibility.Collapsed;
        card.ResumingBadge.Visibility = item?.WatchProgress is null ? Visibility.Collapsed : Visibility.Visible;
        card.WatchProgressBar.Value = item?.WatchProgress?.Percent ?? 0;
        if (card.IsLandscape)
        {
            card.SetCardWidth(card.Width);
            if (item?.WatchProgress is { } progress && item.Type == "series")
            {
                var episode = item.Videos.FirstOrDefault(video => video.Id == progress.VideoId)
                    ?? new VideoItem { Id = progress.VideoId };
                if (episode.EpisodeBadge != "S0  •  E0") card.TitleText.Text = $"{item.Name}  ·  {episode.EpisodeBadge}";
            }
        }
        card.SetFocused(false);
        Windows.UI.Xaml.Automation.AutomationProperties.SetName(card, item?.Name ?? "Title");
    }

    /// <summary>
    /// Set details.
    /// </summary>
    internal void RefreshArtwork() => RefreshArtwork(this);

    private static void RefreshArtwork(PosterCard card, bool usePoster = false)
    {
        var landscape = !usePoster && card.IsLandscape && !string.IsNullOrWhiteSpace(card.Item?.Background);
        var url = landscape ? card.Item?.Background : card.Item?.Poster;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http"))
        {
            if (landscape) RefreshArtwork(card, usePoster: true);
            return;
        }
        var image = new BitmapImage { DecodePixelWidth = card.IsLandscape ? 640 : 360 };
        var brush = new ImageBrush { ImageSource = image, Stretch = Stretch.UniformToFill };
        image.ImageFailed += (_, _) =>
        {
            if (!ReferenceEquals(card.Artwork.Background, brush)) return;
            if (landscape) RefreshArtwork(card, usePoster: true);
            else card.FallbackTitle.Visibility = Visibility.Visible;
        };
        card.Artwork.Background = brush;
        card.FallbackTitle.Visibility = Visibility.Collapsed;
        image.UriSource = uri;
    }

    public void SetDetails(MetaItem? details)
    {
        MetadataText.Text = Item?.WatchProgress is { } progress
            ? $"{progress.Percent:0}% watched · {progress.RemainingText}"
            : details?.CardMetadata ?? "Details unavailable";
        TypeText.Text = Item?.WatchProgress is not null ? "Continue watching  →" :
            Item?.Type == "series" ? "Series · Open for streams" : "Movie · Open for streams";
    }

    private const double LandscapeTitleSpace = 58;
    private const double HorizontalPadding = 28;
    internal static double LandscapeHeight(double width) =>
        Math.Max(1, width - HorizontalPadding) * 9 / 16 + LandscapeTitleSpace;
    internal static double WidthForLandscapeHeight(double height) =>
        (height - LandscapeTitleSpace) * 16 / 9 + HorizontalPadding;

    /// <summary>
    /// Set card width.
    /// </summary>
    public void SetCardWidth(double width, bool featured = false)
    {
        _isFeatured = featured;
        Width = width;
        PosterFrame.Width = Math.Max(1, width - HorizontalPadding);
        PosterFrame.Height = PosterFrame.Width * (IsLandscape ? 9d / 16 : 1.42);
        if (IsLandscape)
        {
            TitleText.TextAlignment = TextAlignment.Left;
            TitleText.FontSize = Math.Clamp(width / 16, 16, 18);
            TitleText.TextWrapping = TextWrapping.Wrap;
            TitleText.MaxLines = 2;
            TitleText.LineHeight = 21;
            TitleText.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            MetadataText.Visibility = Visibility.Collapsed;
            ResumingBadge.Visibility = Visibility.Collapsed;
            RemainingBadge.Visibility = Item?.WatchProgress is null ? Visibility.Collapsed : Visibility.Visible;
            RemainingText.Text = Item?.WatchProgress?.RemainingText ?? "";
            WatchProgressBar.Margin = new Thickness(12, 0, 12, 9);
            WatchProgressBar.Height = 6;
            WatchProgressBar.Foreground = ThemePalette.Brush("HomeAccentBrush", ActualTheme);
            FocusGlow.BorderBrush = ThemePalette.Brush("HomeAccentBrush", ActualTheme);
            FocusGlow.Background = null;
            CardLayout.Padding = new Thickness(14, 6, 14, 6);
            FocusDetails.Margin = new Thickness(0, 4, 0, 0);
            Height = LandscapeHeight(width);
            return;
        }
        TitleText.FontSize = featured ? 19 : Math.Clamp(width / 10, 14, 19);
        MetadataText.FontSize = featured ? 15 : Math.Clamp(width / 13, 12, 14);
        TypeText.FontSize = featured ? 15 : 13;
        UpdateCardHeight();
    }

    /// <summary>
    /// Update card height.
    /// </summary>
    private void UpdateCardHeight()
    {
        // Keep card dimensions stable while controller focus moves.
        TitleText.Measure(new Windows.Foundation.Size(Math.Max(1, Width - 20), double.PositiveInfinity));
        Height = PosterFrame.Height + Math.Max(36, TitleText.DesiredSize.Height) + (_isFeatured ? 54 : 44);
    }

    /// <summary>
    /// Set focused.
    /// </summary>
    public void SetFocused(bool focused)
    {
        // Keep a strong, non-animated focus cue available for TV accessibility
        // settings while animating the card's scale, glow and metadata together.
        IsPosterFocused = focused;
        var animationsEnabled = PrototypeSettings.GetPosterAnimationsEnabled() && !Experience.On("Motion");
        var targetScale = focused && animationsEnabled ? 1.04 : 1;
        var targetOpacity = focused ? 1 : 0;
        // Keep poster information visible and stable; animate only the artwork's focus cue.
        TitleText.MaxLines = IsLandscape ? 2 : 1;
        TitleText.TextTrimming = TextTrimming.CharacterEllipsis;
        Artwork.Opacity = 1;
        ProgressGlow.Opacity = focused && Item?.WatchProgress is not null ? 1 : 0;
        Canvas.SetZIndex(PosterFrame, focused ? 10 : 0);

        _animation?.Stop();
        if (!animationsEnabled)
        {
            PosterScale.ScaleX = PosterScale.ScaleY = targetScale;
            FocusAura.Opacity = FocusGlow.Opacity = FocusOutline.Opacity = targetOpacity;
            return;
        }

        _animation = new Storyboard();
        AddAnimation(PosterScale, "ScaleX", PosterScale.ScaleX, targetScale);
        AddAnimation(PosterScale, "ScaleY", PosterScale.ScaleY, targetScale);
        AddAnimation(FocusAura, "Opacity", FocusAura.Opacity, targetOpacity);
        AddAnimation(FocusGlow, "Opacity", FocusGlow.Opacity, targetOpacity);
        AddAnimation(FocusOutline, "Opacity", FocusOutline.Opacity, targetOpacity);
        AddAnimation(ProgressGlow, "Opacity", ProgressGlow.Opacity,
            focused && Item?.WatchProgress is not null ? 1 : 0);
        _animation.Begin();
    }

    /// <summary>
    /// Add animation.
    /// </summary>
    private void AddAnimation(DependencyObject target, string property, double from, double to)
    {
        var animation = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = new Duration(TimeSpan.FromMilliseconds(120)),
            EnableDependentAnimation = false,
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        _animation!.Children.Add(animation);
    }
}
