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
    private bool _loadingInterfaceSettings;

    // Loading controls on launch/profile switch must not write preferences back.
    private void LoadInterfaceSettings()
    {
        _loadingInterfaceSettings = true;
        try
        {
            SelectComboItem(InterfaceThemePicker, PrototypeSettings.GetInterfaceTheme());
            SelectComboItem(InterfaceZoomPicker, PrototypeSettings.GetInterfaceZoom() + "%");
            SpotlightToggle.IsOn = PrototypeSettings.GetSpotlightEnabled();
            UpdateSpotlightSettingsLabel();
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