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
        Loaded += (_, _) => RefreshArtwork(this);
        Unloaded += (_, _) => { SetFocused(false); Artwork.Background = null; };
        ActualThemeChanged += (_, _) =>
        {
            // Preserve provider artwork when refreshing the fallback palette.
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
        card.SetFocused(false);
        Windows.UI.Xaml.Automation.AutomationProperties.SetName(card, item?.Name ?? "Title");
    }

    /// <summary>
    /// Set details.
    /// </summary>
    private static void RefreshArtwork(PosterCard card)
    {
        if (!Uri.TryCreate(card.Item?.Poster, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")) return;
        var image = new BitmapImage { DecodePixelWidth = 360 };
        var brush = new ImageBrush { ImageSource = image, Stretch = Stretch.UniformToFill };
        image.ImageFailed += (_,_) => { if (ReferenceEquals(card.Artwork.Background,brush)) card.FallbackTitle.Visibility = Visibility.Visible; };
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

    /// <summary>
    /// Set card width.
    /// </summary>
    public void SetCardWidth(double width, bool featured = false)
    {
        _isFeatured = featured;
        Width = width;
        PosterFrame.Width = Math.Max(1, width - 28);
        PosterFrame.Height = PosterFrame.Width * 1.42;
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
        TitleText.MaxLines = 1;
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
