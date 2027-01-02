// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Windows.System;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Data;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Navigation;

// The Blank Page item template is documented at https://go.microsoft.com/fwlink/?LinkId=234238

namespace Open_Stream
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a Frame.
    /// </summary>
    public sealed partial class ShellPage : Page
    {
        private string _beforeDownloads = "Home";
        private string _section = "Home";
        private readonly SolidColorBrush _inactive = new(Colors.Transparent);
        private bool _pointerInRail;
        private const double CollapsedRailWidth = 80;
        private double _railWidth = CollapsedRailWidth;
        private bool _railExpanded;
        private WeakReference<Control>? _contentFocus;
        internal Thickness TvInsets { get; private set; }

        /// <summary>
        /// Initialize the application navigation shell.
        /// </summary>
        public ShellPage()
        {
            InitializeComponent();
            ContentFrame.Tag = this;
            ApplyInterfacePreferences();
            Loaded += OnLoaded;
            Unloaded += OnUnloaded;
            ActualThemeChanged += (_, _) => SelectSection(_section);

        }

        /// <summary>
        /// On loaded.
        /// </summary>
        internal void ApplyInterfacePreferences()
        {
            Services.ThemePalette.SetContrast(Services.Experience.On("Contrast"));
            RequestedTheme = Services.PrototypeSettings.GetInterfaceTheme() switch
            {
                "Light" => ElementTheme.Light,
                "Dark" => ElementTheme.Dark,
                _ => ElementTheme.Default
            };
            UpdateInterfaceViewport();
        }

        private void ZoomViewportSizeChanged(object sender, SizeChangedEventArgs e) => UpdateInterfaceViewport();

        internal void TranslateRail()
        {
            foreach (var button in Destinations.Children.OfType<Button>())
            {
                if (button.Tag is not string key || button.Content is not StackPanel panel) continue;
                string text = MainPage.Caption(key);
                foreach (var label in panel.Children.OfType<TextBlock>()) label.Text = text;
                Windows.UI.Xaml.Automation.AutomationProperties.SetName(button,text);
                ToolTipService.SetToolTip(button,text);
            }
        }

        private void UpdateInterfaceViewport()
        {
            if (ZoomViewport is null || ShellSurface is null || ContentFrame is null ||
                ZoomViewport.ActualWidth <= 0 || ZoomViewport.ActualHeight <= 0) return;

            // Keep native video presentation at its normal dimensions during playback.
            var zoom = ContentFrame.Content is PlayerPage ? 100 : Services.PrototypeSettings.GetInterfaceZoom();
            var (width, height) = Services.InterfacePreferences.LayoutViewport(
                ZoomViewport.ActualWidth, ZoomViewport.ActualHeight, zoom);
            ShellSurface.Width = width;
            ShellSurface.Height = height;
            if (App.IsXbox)
            {
                var (horizontal, vertical) = Services.TvLayout.XboxInsets(width, height);
                TvInsets = new Thickness(horizontal, vertical, horizontal, vertical);
                _railWidth = horizontal + 68;
                Rail.Padding = new Thickness(horizontal, vertical, 8, vertical);
                RailBrand.Margin = new Thickness(12, 0, 0, 14);
                RailScroll.Margin = new Thickness(0);
                RailScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
                var safeHeight = height - 2 * vertical;
                var (buttonHeight, spacing) = Services.TvLayout.XboxRailLayout(safeHeight, Destinations.Children.Count);
                Destinations.Spacing = spacing;
                foreach (var button in Destinations.Children.OfType<Button>())
                    button.Height = buttonHeight;
                RailScroll.MaxHeight = Math.Max(1, safeHeight - 44);
            }
            else
            {
                // Short desktop windows keep every destination reachable by shrinking
                // the rail first, then scrolling if the compact targets still overflow.
                var compact = height < 640;
                Rail.Padding = compact ? new Thickness(8, 8, 8, 8) : new Thickness(10, 27, 10, 27);
                RailBrand.Margin = compact ? new Thickness(12, 0, 0, 8) : new Thickness(12, 0, 0, 26);
                var brand = compact ? 38 : 56;
                var safeHeight = height - Rail.Padding.Top - Rail.Padding.Bottom - brand;
                var (buttonHeight, spacing) = Services.TvLayout.DesktopRailLayout(safeHeight, Destinations.Children.Count);
                Destinations.Spacing = spacing;
                foreach (var button in Destinations.Children.OfType<Button>())
                    button.Height = buttonHeight;
                // Viewbox measurement can leave the scroller unbounded, so cap it
                // to the remaining rail height and let overflow scroll into view.
                RailScroll.MaxHeight = Math.Max(1, safeHeight);
            }
            SetRailExpanded(_railExpanded);
            UpdateContentInset();
        }

        // Keep page content beside the rail so expansion reflows instead of covering titles.
        private void UpdateContentInset()
        {
            if (ContentFrame is null || Rail is null) return;
            var player = ContentFrame.Content is PlayerPage || Rail.Visibility != Visibility.Visible;
            var inset = player ? 0 : Math.Max(_railWidth, Rail.Width);
            ContentFrame.Margin = new Thickness(inset, 0, 0, 0);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SystemNavigationManager.GetForCurrentView().BackRequested += OnBack;
            if (ContentFrame.Content is null) ContentFrame.Navigate(typeof(MainPage));
            SetRailExpanded(false);
            SelectSection(_section);
        }

        /// <summary>
        /// On unloaded.
        /// </summary>
        private void OnUnloaded(object sender, RoutedEventArgs e) =>
            SystemNavigationManager.GetForCurrentView().BackRequested -= OnBack;

        /// <summary>
        /// Select section.
        /// </summary>
        internal void SelectSection(string section)
        {
            _section = section;
            // Distinguish the current destination from keyboard/controller focus.
            foreach (var button in Destinations.Children.OfType<Button>())
            {
                var selected = Equals(button.Tag, section);
                button.Background = _inactive;
                button.BorderBrush = selected ? Services.ThemePalette.Brush("HomeAccentBrush", ActualTheme) : _inactive;
                button.BorderThickness = new Thickness(4, 0, 0, 0);
                button.Padding = new Thickness(8, 6, 12, 6);
                button.Foreground = Services.ThemePalette.Brush(selected ? "HomeActiveBrush" : "MutedTextBrush", ActualTheme);
            }
        }

        /// <summary>
        /// Focus left rail.
        /// </summary>
        internal void FocusLeftRail()
        {
            if (FocusManager.GetFocusedElement() is Control focused && !Destinations.Children.Contains(focused))
                _contentFocus = new WeakReference<Control>(focused);
            Destinations.Children.OfType<Button>().First(b => Equals(b.Tag, _section)).Focus(FocusState.Keyboard);
        }

        /// <summary>
        /// Focus content.
        /// </summary>
        internal void FocusContent()
        {
            if (ContentFrame.Content is MainPage main &&
                ((App.IsXbox && main.FocusHomeContent()) || main.FocusDiscoverContent())) return;
            if (ContentFrame.Content is DependencyObject page &&
                FocusManager.FindFirstFocusableElement(page) is Control first)
                first.Focus(FocusState.Keyboard);
        }

        /// <summary>
        /// Open section.
        /// </summary>
        private void OpenSection(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string section }) return;
            _contentFocus = null;
            // Downloads can be opened from a details card or from the rail.
            if (section == "Downloads")
            {
                if (ContentFrame.Content is not Views.DownloadsPage)
                    ContentFrame.Navigate(typeof(Views.DownloadsPage));
                FocusContent();
                return;
            }
            if (ContentFrame.Content is Views.DownloadsPage && ContentFrame.CanGoBack)
                ContentFrame.GoBack();
            if (ContentFrame.Content is not MainPage && ContentFrame.CanGoBack)
                ContentFrame.GoBack();
            if (ContentFrame.Content is MainPage main)
            {
                FocusContent();
                main.OpenSection(section);
                UpdateRailExpansion();
            }
        }

        /// <summary>
        /// Content navigated.
        /// </summary>
        private void ContentNavigated(object sender, NavigationEventArgs e)
        {
            // Keep crash reports independent of private navigation parameters.
            App.ActivePage = e.SourcePageType?.Name ?? "Shell";
            if (e.SourcePageType == typeof(Views.DownloadsPage))
            {
                _beforeDownloads = _section;
                SelectSection("Downloads");
            }
            else if (_section == "Downloads") SelectSection(_beforeDownloads);
            bool player = e.SourcePageType == typeof(PlayerPage);
            Rail.Visibility = player ? Visibility.Collapsed : Visibility.Visible;
            if (player) _pointerInRail = false;
            UpdateInterfaceViewport();
            _contentFocus = null;
            UpdateRailExpansion();
        }


        // Pointer hover and controller/keyboard focus are the only reasons to expand.
        private void RailPointerEntered(object sender, PointerRoutedEventArgs e)
        {
            if (e.Pointer.PointerDeviceType != Windows.Devices.Input.PointerDeviceType.Mouse) return;
            _pointerInRail = true;
            UpdateRailExpansion();
        }

        private void RailPointerExited(object sender, PointerRoutedEventArgs e)
        {
            if (e.Pointer.PointerDeviceType != Windows.Devices.Input.PointerDeviceType.Mouse) return;
            // Ignore exits from child elements while the pointer remains inside the rail.
            var point = e.GetCurrentPoint(Rail).Position;
            if (point.X >= 0 && point.Y >= 0 && point.X < Rail.ActualWidth && point.Y < Rail.ActualHeight) return;
            _pointerInRail = false;
            UpdateRailExpansion();
        }

        private void RailGotFocus(object sender, RoutedEventArgs e) => UpdateRailExpansion();

        private void UpdateRailExpansion()
        {
            var keyboardFocus = Destinations.Children.OfType<Button>()
                .Any(button => button.FocusState == FocusState.Keyboard);
            SetRailExpanded(_pointerInRail || keyboardFocus);
        }

        // Hide the label at compact width instead of allowing the brand text to overflow.
        private void SetRailExpanded(bool expanded)
        {
            _railExpanded = expanded;
            Rail.Width = expanded ? _railWidth + 160 : _railWidth;
            RailBrandLabel.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            foreach (var button in Destinations.Children.OfType<Button>())
                if (button.Content is StackPanel panel)
                    foreach (var label in panel.Children.OfType<TextBlock>())
                        label.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;
            UpdateContentInset();
        }

        /// <summary>
        /// Rail lost focus.
        /// </summary>
        private async void RailLostFocus(object sender, RoutedEventArgs e)
        {
            // Focus can move between rail buttons; wait until the transfer completes.
            await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Low, UpdateRailExpansion);
        }

        /// <summary>
        /// Rail key down.
        /// </summary>
        private void RailKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.GamepadY && ContentFrame.Content is MainPage main)
            {
                e.Handled = true;
                main.OpenSection("Search");
                return;
            }
            if (e.Key is VirtualKey.GamepadDPadRight or VirtualKey.GamepadLeftThumbstickRight or VirtualKey.Right)
            {
                if (_contentFocus is null || !_contentFocus.TryGetTarget(out var previous) || !previous.Focus(FocusState.Keyboard))
                    FocusContent();
                e.Handled = true;
            }
        }

        /// <summary>
        /// Handle directional focus at the boundary between content and the navigation rail.
        /// </summary>
        private void ContentFocusBoundary(UIElement sender, NoFocusCandidateFoundEventArgs args)
        {
            if (args.Direction == FocusNavigationDirection.Left && Rail.Visibility == Visibility.Visible)
            {
                FocusLeftRail();
                args.Handled = true;
            }
        }

        /// <summary>
        /// Route system back requests through the current navigation context.
        /// </summary>
        private void OnBack(object? sender, BackRequestedEventArgs e)
        {
            if (e.Handled) return;
            if (ContentFrame.Content is MainPage main && main.TryGoBack()) e.Handled = true;
            else if (ContentFrame.Content is PlayerPage player && player.CloseOptions()) e.Handled = true;
            else if (ContentFrame.Content is Views.DownloadsPage downloads && downloads.CloseOverlay()) e.Handled = true;
            else if (ContentFrame.CanGoBack)
            {
                ContentFrame.GoBack();
                e.Handled = true;
            }
            else if (!_railExpanded)
            {
                FocusLeftRail();
                e.Handled = true;
            }
        }
    }
}
