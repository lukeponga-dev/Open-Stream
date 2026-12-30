// Open Stream - Windows and Xbox
// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using Open_Stream.Models;
using Open_Stream.Services;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media.Imaging;

namespace Open_Stream;

public sealed partial class MainPage
{
    private MetaItem? _previewItem;

    // Leave the full width to Spotlight copy on narrow windows.
    private void HeroSizeChanged(object sender, SizeChangedEventArgs e) =>
        HeroActions.Visibility = e.NewSize.Width >= 920 ? Visibility.Visible : Visibility.Collapsed;

    private void UpdatePreview(MetaItem? selected = null, MetaItem? details = null)
    {
        // Never carry a previous search or account into the next result set.
        var item = selected ?? (_previewItem != null && DiscoverGrid.Items.Contains(_previewItem)
            ? _previewItem : DiscoverGrid.Items.FirstOrDefault() as MetaItem);
        if (item == null || DiscoverGrid.Visibility != Visibility.Visible ||
            !TvLayout.FitsDiscoverPreview(DiscoverPanel.ActualWidth, DiscoverPanel.ActualHeight))
        {
            TitlePreview.Visibility = Visibility.Collapsed;
            PreviewArt.Source = null;
            _previewItem = null;
            return;
        }
        if (ReferenceEquals(item, _previewItem) && details == null) return;
        _previewItem = item;
        var info = details ?? item;
        TitlePreview.Visibility = Visibility.Visible;
        PreviewName.Text = item.Name;
        PreviewMeta.Text = info.CardMetadata;
        PreviewStory.Text = info.Description ?? item.Description ?? "";
        PreviewGenres.Text = string.Join("  /  ", (info.Genres ?? item.Genres ?? new()).Take(3));
        PreviewCast.Text = info.Cast is { Count: > 0 } ? "With " + string.Join(", ", info.Cast.Take(3)) : "";
        // Decode only the small preview and avoid loading the same image twice.
        if (Uri.TryCreate(info.Background ?? item.Background ?? item.Poster, UriKind.Absolute, out var uri)
            && uri.Scheme is "https" or "http")
        {
            if ((PreviewArt.Source as BitmapImage)?.UriSource != uri)
                PreviewArt.Source = new BitmapImage { DecodePixelWidth = 612, UriSource = uri };
        }
        else PreviewArt.Source = null;
        PreviewArt.Visibility = PreviewArt.Source == null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OpenPreview(object sender, RoutedEventArgs e)
    {
        if (_previewItem == null || !DiscoverGrid.Items.Contains(_previewItem)) return;
        _returnTitle = _previewItem;
        _returnGrid = DiscoverGrid;
        _lastFocusedItem = DiscoverGrid.ContainerFromItem(_previewItem) as Control;
        Frame.Navigate(typeof(DetailsPage), _previewItem);
    }

    private void LibraryFilterChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LibraryGrid != null && EmptyLibraryText != null) RefreshLibrary();
    }

    private IReadOnlyList<MetaItem> LibraryResults()
    {
        var library = PrototypeSettings.GetLibrary();
        EmptyLibraryText.Text = library.Count == 0 ? "Open a title and choose Add to library."
            : "No saved titles match these filters.";
        // Build one index for the whole library, independent of Home's limited resume shelf.
        var history = PrototypeSettings.LibraryHistory().GroupBy(p => (p.Item.Type, p.Item.Id))
            .ToDictionary(group => group.Key, group => group.OrderByDescending(p => p.UpdatedAt).First());
        var matches = new List<MetaItem>();
        foreach (var item in library)
        {
            if ((LibraryType.SelectedIndex == 1 && item.Type != "movie") ||
                (LibraryType.SelectedIndex == 2 && item.Type != "series")) continue;
            history.TryGetValue((item.Type, item.Id), out var progress);
            item.WatchProgress = progress != null && WatchHistoryMerge.IsResumable(progress) ? progress : null;
            item.IsWatched = progress != null && (progress.PositionSeconds == 0 || progress.Percent >= 95);
            if (LibraryStateFilter.SelectedIndex switch
            {
                1 => item.WatchProgress != null,
                2 => item.IsWatched,
                3 => progress == null,
                _ => true
            }) matches.Add(item);
        }
        return LibraryOrder.SelectedIndex switch
        {
            0 => matches.OrderByDescending(i => history.TryGetValue((i.Type, i.Id), out var p) ? p.UpdatedAt : DateTimeOffset.MinValue).ToList(),
            1 => matches.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            2 => matches.OrderByDescending(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList(),
            _ => matches
        };
    }

    // Match both category labels and common settings within each page.
    private void FilterSettings(object sender, TextChangedEventArgs e)
    {
        if (PrefsTab9 == null) return;
        var query = ((TextBox)sender).Text.Trim();
        var tabs = new[] { PrefsTab0, PrefsTab1, PrefsTab2, PrefsTab3, PrefsTab4, PrefsTab5, PrefsTab6, PrefsTab7, PrefsTab8, PrefsTab9 };
        string[] terms = { "theme zoom animations language", "spotlight catalogues shelves home", "autoplay resume quality",
            "language tracks", "language size colour background delay", "server cache buffering", "stremio sync add-ons",
            "account avatar", "contrast motion text", "version diagnostics updates" };
        var count = 0;
        for (int i = 0; i < tabs.Length; i++)
        {
            var name = Windows.UI.Xaml.Automation.AutomationProperties.GetName(tabs[i]);
            var match = (name + " " + terms[i]).Contains(query, StringComparison.CurrentCultureIgnoreCase);
            tabs[i].Visibility = match ? Visibility.Visible : Visibility.Collapsed;
            if (match) count++;
        }
        NoSettingsResults.Visibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}