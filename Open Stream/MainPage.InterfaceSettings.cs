// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Linq;
using System.Threading;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Open_Stream.Services;

namespace Open_Stream;

public sealed partial class MainPage
{
    private int _preferencesIndex;
    private bool _syncingCategory;

    // Preserve the selected section across zoom changes and return from diagnostics.
    private void SelectPreferenceTab(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out int index))
            DisplayPreferences(index, true);
    }

    private void SelectCompactPreference(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncingCategory && sender is ComboBox { SelectedIndex: >= 0 } picker)
            DisplayPreferences(picker.SelectedIndex, true);
    }

    private void DisplayPreferences(int index, bool enter)
    {
        var pages = new[] { PrefsPage0, PrefsPage1, PrefsPage2, PrefsPage3, PrefsPage4, PrefsPage5, PrefsPage6, PrefsPage7, PrefsPage8, PrefsPage9 };
        var tabs = new[] { PrefsTab0, PrefsTab1, PrefsTab2, PrefsTab3, PrefsTab4, PrefsTab5, PrefsTab6, PrefsTab7, PrefsTab8, PrefsTab9 };
        if (index < 0 || index >= pages.Length) return;
        _preferencesIndex = index;
        _syncingCategory = true;
        try { PrefsCompact.SelectedIndex = index; }
        finally { _syncingCategory = false; }
        for (int i = 0; i < tabs.Length; i++)
        {
            bool active = i == index;
            // Keep essential settings together in a single scrolling view.
            pages[i].Visibility = i is 0 or 1 or 5 or 6 or 7 or 9 ? Visibility.Visible : Visibility.Collapsed;
            // Keep the selected category visible while focus is in the right pane.
            var clear = new Windows.UI.Xaml.Media.SolidColorBrush(Windows.UI.Colors.Transparent);
            tabs[i].Background = active ? ThemePalette.Brush("AccentSoftBrush", ActualTheme) : clear;
            tabs[i].BorderBrush = active ? ThemePalette.Brush("AccentBrush", ActualTheme) : clear;
            if (tabs[i].Content is StackPanel content)
            {
                var ink = ThemePalette.Brush(active ? "AccentTextBrush" : "MutedTextBrush", ActualTheme);
                foreach (var icon in content.Children.OfType<FontIcon>()) icon.Foreground = ink;
                foreach (var label in content.Children.OfType<TextBlock>()) label.Foreground = ink;
            }
        }
        if (!enter) return;
        PrefsScroll.ChangeView(null, 0, null, true);
        if (FocusManager.FindFirstFocusableElement(pages[index]) is Control first)
            first.Focus(FocusState.Keyboard);
    }

    // Measure effective pixels after zoom, including the space used by the app rail.
    private void PreferencesSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (e.NewSize.Width <= 0 || PrefsRow4 is null) return;
        bool compact = e.NewSize.Width < 710;
        bool stack = e.NewSize.Width < 470;
        var focus = FocusManager.GetFocusedElement();
        var tabs = new[] { PrefsTab0, PrefsTab1, PrefsTab2, PrefsTab3, PrefsTab4, PrefsTab5, PrefsTab6, PrefsTab7, PrefsTab8, PrefsTab9 };
        PrefsRail.Visibility = Visibility.Collapsed; PrefsRail.Width = 0;
        PrefsCompact.Visibility = Visibility.Collapsed;
        foreach (var row in new[] { PrefsRow0, PrefsRow1, PrefsRow2, PrefsRow3, PrefsRow4 })
        {
            var value = (FrameworkElement)row.Children[1];
            Grid.SetRow(value, stack ? 1 : 0);
            Grid.SetColumn(value, stack ? 0 : 1);
            row.ColumnSpacing = stack ? 0 : 12;
            if (value is ComboBox) value.Width = stack ? double.NaN : 194;
        }
        DisplayPreferences(_preferencesIndex, false);
        if (compact && tabs.Any(tab => ReferenceEquals(tab, focus))) PrefsCompact.Focus(FocusState.Keyboard);
        else if (!compact && ReferenceEquals(focus, PrefsCompact)) tabs[_preferencesIndex].Focus(FocusState.Keyboard);
    }

    private bool _loadingInterfaceSettings;

    // Loading controls on launch/profile switch must not write preferences back.
    private void LoadInterfaceSettings()
    {
        // Do not generate the additional experimental preference controls.
        _loadingInterfaceSettings = true;
        try
        {
            LanguagePicker.SelectedIndex = Experience.Get("Language") == "es" ? 1 : 0;
            SelectComboItem(InterfaceThemePicker, PrototypeSettings.GetInterfaceTheme());
            SelectComboItem(InterfaceZoomPicker, PrototypeSettings.GetInterfaceZoom() + "%");
            SpotlightToggle.IsOn = PrototypeSettings.GetSpotlightEnabled();
            UpdateSpotlightSettingsLabel();
            ApplyLanguage();
            Shell?.ApplyInterfacePreferences();
            if (!SpotlightToggle.IsOn) FeaturedHero.Visibility = Visibility.Collapsed;
        }
        finally { _loadingInterfaceSettings = false; }
    }

    private void InterfaceThemeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingInterfaceSettings || InterfaceThemePicker?.SelectedItem is not ComboBoxItem item) return;
        PrototypeSettings.SetInterfaceTheme(item.Content?.ToString() ?? "System");
        Shell?.ApplyInterfacePreferences();
        DisplayPreferences(_preferencesIndex, false);
        // Rebuild generated Home controls with the newly selected palette on the next visit.
        _homeCatalogKey = null;
    }

    private void InterfaceZoomChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingInterfaceSettings || InterfaceZoomPicker?.SelectedItem is not ComboBoxItem item) return;
        if (!int.TryParse(item.Content?.ToString()?.TrimEnd('%'), out var percent)) return;
        PrototypeSettings.SetInterfaceZoom(percent);
        Shell?.ApplyInterfacePreferences();
    }

    private void SpotlightChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingInterfaceSettings || SpotlightToggle is null || SpotlightCatalogButton is null) return;
        PrototypeSettings.SetSpotlightEnabled(SpotlightToggle.IsOn);
        InvalidateSpotlight();
        UpdateSpotlightSettingsLabel();
    }

    private void InvalidateSpotlight()
    {
        // Do not reuse an in-flight home result calculated from obsolete profile settings.
        _homeCatalogRequest?.Cancel();
        _homeCatalogKey = null;
        _featuredItems.Clear();
        SettingsArtwork.Visibility = Visibility.Collapsed;
        _featuredItem = null;
        FeaturedHero.Visibility = Visibility.Collapsed;
        UpdateFeaturedNavigation();
    }

    private void UpdateSpotlightSettingsLabel()
    {
        var selected = PrototypeSettings.GetSpotlightCatalogs();
        SpotlightCatalogButton.Content = selected is null ? "All installed catalogues" :
            selected.Count == 0 ? "No catalogues selected" :
            selected.Count == 1 ? "1 catalogue selected" : $"{selected.Count} catalogues selected";
        SpotlightCatalogButton.IsEnabled = SpotlightToggle.IsOn;
        SpotlightSettingsStatus.Text = "";
    }

    private async void ChooseSpotlightCatalogs(object sender, RoutedEventArgs e)
    {
        var config = CatalogConfigurationKey();
        SpotlightCatalogButton.IsEnabled = false;
        SpotlightSettingsStatus.Text = "Loading installed catalogues...";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            var catalogues = (await GetInstalledCatalogsAsync(timeout.Token))
                .GroupBy(option => option.SelectionKey).Select(group => group.First()).ToList();
            if (config != CatalogConfigurationKey() || SettingsPanel.Visibility != Visibility.Visible) return;
            if (catalogues.Count == 0)
            {
                SpotlightSettingsStatus.Text = "No browseable catalogues found. Install an add-on or check your connection.";
                return;
            }

            var selected = PrototypeSettings.GetSpotlightCatalogs();
            var choices = catalogues.Select(option => new CheckBox
            {
                Content = option.Label + " (" + new Models.DiscoverTypeOption(option.Catalog.Type).Label + ")",
                Tag = option.SelectionKey,
                IsChecked = InterfacePreferences.IncludesCatalog(selected, option.SelectionKey),
                MinHeight = 48,
                FontSize = 17
            }).ToList();
            var list = new StackPanel { Spacing = 6, XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled };
            foreach (var choice in choices) list.Children.Add(choice);
            var dialog = new ContentDialog
            {
                Title = "Spotlight catalogues",
                RequestedTheme = ActualTheme,
                Content = new ScrollViewer { Content = list, MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
                PrimaryButtonText = "Save",
                SecondaryButtonText = "Use all",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary
            };
            var result = await dialog.ShowAsync();
            if (config != CatalogConfigurationKey() || SettingsPanel.Visibility != Visibility.Visible) return;
            if (result == ContentDialogResult.Primary)
            {
                // If a provider is temporarily unavailable, preserve its previously selected key.
                var visibleKeys = choices.Select(choice => (string)choice.Tag).ToHashSet(StringComparer.Ordinal);
                var retained = selected?.Where(key => !visibleKeys.Contains(key)) ?? Enumerable.Empty<string>();
                PrototypeSettings.SetSpotlightCatalogs(retained.Concat(choices.Where(choice => choice.IsChecked == true).Select(choice => (string)choice.Tag)));
            }
            else if (result == ContentDialogResult.Secondary)
                PrototypeSettings.SetSpotlightCatalogs(null);
            else
            {
                SpotlightSettingsStatus.Text = "";
                return;
            }
            InvalidateSpotlight();
            UpdateSpotlightSettingsLabel();
            SpotlightSettingsStatus.Text = "Saved. Spotlight will update when you return to Home.";
        }
        catch (OperationCanceledException)
        {
            SpotlightSettingsStatus.Text = "Loading catalogues timed out. Try again.";
        }
        catch (Exception exception)
        {
            DiagnosticsService.Current.Warn("settings", "Spotlight catalogues: " + exception.GetType().Name);
            SpotlightSettingsStatus.Text = "Could not load catalogues. Try again.";
        }
        finally { SpotlightCatalogButton.IsEnabled = SpotlightToggle.IsOn; }
    }
}
