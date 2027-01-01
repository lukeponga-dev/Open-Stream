// Open Stream | GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Open_Stream.Models;
using Open_Stream.Controls;
using Open_Stream.Services;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
namespace Open_Stream;

public sealed partial class MainPage
{
    // Cache only a few provider pages. Explicit Refresh always bypasses the cache.
    private readonly BoundedCache<(string?,string,string?,int),List<MetaItem>> _pageCache =
        new(8,TimeSpan.FromMinutes(3));
    private double _maxShelfWidth = 350;

    private double ShelfWidth(double width) =>
        App.IsXbox ? TvLayout.XboxShelfWidth(width) :
        Math.Clamp(width / 5, Math.Min(180, Math.Max(1, width)), _maxShelfWidth);

    internal bool FocusHomeContent()
    {
        if (HomePanel.Visibility != Visibility.Visible || HomeShelves.Visibility != Visibility.Visible)
            return false;
        if (FeaturedHero.Visibility == Visibility.Visible && FeaturedPlayButton.Focus(FocusState.Keyboard))
            return true;
        var header = ContinueWatchingShelf.Visibility == Visibility.Visible ? ContinueWatchingHeader : FirstHomeHeader();
        return header?.Focus(FocusState.Keyboard) == true;
    }

    private void HomeShelvesSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var viewport = e.NewSize;
        if (viewport.Width <= 0 || viewport.Height <= 0) return;

        // Reserve space for both headings and both rows of cards, including their titles.
        var headings = 2 * (ContinueWatchingHeader.MinHeight + HomeRows.Spacing);
        var available = viewport.Height - headings - 4;
        var heroHeight = Math.Clamp(viewport.Height * 0.35, 230, 470);
        _maxShelfWidth = Math.Clamp(PosterCard.WidthForLandscapeHeight((available - heroHeight) / 2), 180, 350);
        var rowHeight = PosterCard.LandscapeHeight(ShelfWidth(viewport.Width));
        if (App.IsXbox)
        {
            // Keep a complete first shelf on screen. Use the second row only when
            // both rows, their headings and the spotlight fit at the current zoom.
            var shelfHeight = rowHeight + ContinueWatchingHeader.MinHeight + HomeRows.Spacing;
            var twoRows = viewport.Height - 2 * shelfHeight - InstalledHomeShelves.Spacing;
            var remaining = twoRows >= 230 ? twoRows : viewport.Height - shelfHeight;
            FeaturedHero.Height = Math.Clamp(remaining, 190, 470);
        }
        else
            FeaturedHero.Height = Math.Max(230, Math.Min(heroHeight, available - 2 * rowHeight));

        var compact = FeaturedHero.Height < 270 || viewport.Width < 520;
        FeaturedTitleText.FontSize = Math.Clamp(viewport.Width * 0.033, 25, compact ? 34 : FeaturedHero.Height * 0.13);
        FeaturedTitleText.LineHeight = FeaturedTitleText.FontSize * 1.16;
        FeaturedLabel.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        FeaturedDescriptionText.FontSize = viewport.Width < 1000 ? 16 : 18;
        FeaturedDescriptionText.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        FeaturedIndicators.Visibility = viewport.Width < 1100 ? Visibility.Collapsed : Visibility.Visible;
        if (App.IsXbox)
        {
            FeaturedLabel.Visibility = Visibility.Collapsed;
            FeaturedDescriptionText.Visibility = FeaturedHero.Height >= 268 ? Visibility.Visible : Visibility.Collapsed;
            FeaturedMetadataText.FontSize = compact ? 16 : 18;
        }

        ResizeShelf(ContinueWatchingGrid);
        foreach (var shelf in InstalledHomeShelves.Children.OfType<StackPanel>())
            foreach (var grid in shelf.Children.OfType<GridView>())
                ResizeShelf(grid);
    }

    private static int TrendingPriority(DiscoverCatalogOption option)
    {
        var catalog = option.Catalog;
        if (catalog.Type is not ("movie" or "series") || catalog.Extra.Any(extra => extra.IsRequired))
            return 0;

        var label = $"{catalog.Id} {catalog.Name}";
        if (label.Contains("trending", StringComparison.OrdinalIgnoreCase))
            return label.Contains("day", StringComparison.OrdinalIgnoreCase) ||
                   label.Contains("today", StringComparison.OrdinalIgnoreCase) ? 3 : 2;
        if (label.Contains("popular", StringComparison.OrdinalIgnoreCase) ||
            (option.Addon.ManifestUri == StremioAddonClient.CinemetaManifest && catalog.Id == "top"))
            return 1;
        return 0;
    }

    private void AddRecommendations(IEnumerable<MetaItem> available)
    {
        var history = PrototypeSettings.RecentTitles().Select(p => p.Item);
        var saved = PrototypeSettings.GetLibrary().Take(40).ToList();
        var known = history.Concat(saved).Select(i => (i.Type,i.Id)).ToHashSet();
        var titles = available.DistinctBy(i => (i.Type,i.Id)).ToList();
        // Use only local genre overlap, without sending viewing history to a recommendation service.
        var genres = saved.Concat(titles.Where(i => known.Contains((i.Type,i.Id))))
            .SelectMany(i => i.Genres ?? new()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var recommendations = titles.Where(i => !known.Contains((i.Type,i.Id)))
            .Select(i => (Item:i,Score:i.Genres?.Count(genres.Contains) ?? 0))
            .Where(p => p.Score > 0).OrderByDescending(p => p.Score).Take(10).Select(p => p.Item).ToList();
        if (recommendations.Count > 0) AddHomeCatalogShelf(null,recommendations,"Recommended for you");
    }

    private void RequestMoreTitles()
    {
        if (_browseRequest is null && _browseHasMore && _activeBrowse != null &&
            DiscoverPanel.Visibility == Visibility.Visible && DiscoverMoreButton.Visibility == Visibility.Visible)
            _ = BrowseCatalogAsync(true,true);
    }

    private void MarkSelectedGenre()
    {
        foreach (var button in DiscoverChips.Children.OfType<Button>())
            if (button.Tag is int n)
                button.Style = (Style)Application.Current.Resources[n == DiscoverGenrePicker.SelectedIndex ? "AddonSelectedTabButtonStyle":"AddonTabButtonStyle"];
    }

    private void RefreshDiscoverChips()
    {
        DiscoverChips.Children.Clear();
        foreach (var type in new[]{"movie","series"})
        {
            int index = _discoverTypes.IndexOf(type);
            if (index < 0) continue;
            var tab = new Button {Content = type == "movie" ? "Movies":"TV series",
                Style = (Style)Application.Current.Resources[index == DiscoverTypePicker.SelectedIndex ? "AddonSelectedTabButtonStyle":"AddonTabButtonStyle"]};
            tab.Click += (_,_) => { DiscoverTypePicker.SelectedIndex = index; DiscoverCatalogPicker.Focus(FocusState.Keyboard); };
            DiscoverChips.Children.Add(tab);
        }
        bool popular = SelectedCatalog?.Catalog.Name?.Contains("popular",StringComparison.OrdinalIgnoreCase) == true ||
            SelectedCatalog?.Catalog.Id?.Contains("popular",StringComparison.OrdinalIgnoreCase) == true;
        var sort = new ComboBox { ItemsSource = new[]{popular ? "Popularity" : "Provider order","Rating","Release year"}, MinHeight=42,FontSize=16,
            SelectedIndex = Experience.Get("Sort") switch { "Rating"=>1,"Release year"=>2,_=>0 } };
        Windows.UI.Xaml.Automation.AutomationProperties.SetName(sort,"Sort loaded catalogue titles");
        sort.SelectionChanged += (_,_) => {
            if (sort.SelectedItem is not string mode || _activeBrowse is null) return;
            Experience.Set("Sort",mode);
            var sorted = SortTitles(DiscoverGrid.Items.OfType<MetaItem>()).ToList();
            if (mode is "Provider order" or "Popularity") { BrowseChangedFilters(); return; }
            DiscoverGrid.Items.Clear();
            foreach (var item in sorted) DiscoverGrid.Items.Add(item);
        };
        DiscoverChips.Children.Add(sort);
        if (DiscoverGenrePicker.IsEnabled)
            for (int n=0;n<Math.Min(8,DiscoverGenrePicker.Items.Count);n++)
            {
                int index=n;
                var chip = new Button { Content=DiscoverGenrePicker.Items[n]?.ToString(), Tag=index };
                chip.Click += (_,_) => DiscoverGenrePicker.SelectedIndex=index;
                DiscoverChips.Children.Add(chip);
            }
        MarkSelectedGenre();
    }

    private static IEnumerable<MetaItem> SortTitles(IEnumerable<MetaItem> items) => Experience.Get("Sort") switch
    {
        "Rating" => items.OrderByDescending(i => InterfacePreferences.Rating(i.ImdbRating)),
        "Release year" => items.OrderByDescending(i => InterfacePreferences.Year(i.ReleaseInfo)),
        _ => items
    };

    private void ContinueWatchingRightTapped(object sender, Windows.UI.Xaml.Input.RightTappedRoutedEventArgs e)
    {
        DependencyObject? node = e.OriginalSource as DependencyObject;
        while (node is not null && node is not GridViewItem)
            node = VisualTreeHelper.GetParent(node);
        if (node is GridViewItem { Content: MetaItem item })
        {
            ShowContinueWatchingMenu((FrameworkElement)node, item);
            e.Handled = true;
        }
    }

    private void ShowContinueWatchingMenu(FrameworkElement anchor, MetaItem item)
    {
        if (item.WatchProgress is not { } progress) return;
        var menu = new MenuFlyout();
        void Open(bool play)
        {
            _returnGrid = ContinueWatchingGrid;
            _returnTitle = item;
            _lastFocusedItem = anchor as Control;
            Frame.Navigate(typeof(DetailsPage), new DetailsPage.FeaturedRequest(item, play, progress.VideoId));
        }
        var resume = new MenuFlyoutItem { Text = "Resume" };
        resume.Click += (_, _) => Open(true);
        menu.Items.Add(resume);
        var restart = new MenuFlyoutItem { Text = "Start over" };
        restart.Click += (_, _) => { PrototypeSettings.RemoveWatchProgress(progress); Open(true); };
        menu.Items.Add(restart);
        var remove = new MenuFlyoutItem { Text = "Remove from Continue Watching" };
        remove.Click += (_, _) =>
        {
            PrototypeSettings.RemoveWatchProgress(progress);
            RefreshContinueWatching();
            ContinueWatchingHeader.Focus(FocusState.Keyboard);
        };
        menu.Items.Add(remove);
        var details = new MenuFlyoutItem { Text = "View details" };
        details.Click += (_, _) => Open(false);
        menu.Items.Add(details);
        menu.ShowAt(anchor);
    }

    private void HandleDashboardKeys(object sender, KeyRoutedEventArgs e)
    {
        if (e.Handled || FocusManager.GetFocusedElement() is not Control focus || focus is TextBox or PasswordBox or ComboBox { IsDropDownOpen:true }) return;
        if (SettingsPanel.Visibility == Visibility.Visible && e.Key is VirtualKey.GamepadLeftShoulder or VirtualKey.GamepadRightShoulder)
        {
            DisplayPreferences((_preferencesIndex + (e.Key == VirtualKey.GamepadRightShoulder ? 1 : 9)) % 10,true);
            e.Handled = true;
            return;
        }
        if (e.Key is VirtualKey.GamepadX or VirtualKey.GamepadMenu && focus is GridViewItem { Content: MetaItem item })
        {
            if (ContinueWatchingGrid.Items.Contains(item) && item.WatchProgress is not null)
            {
                ShowContinueWatchingMenu(focus, item);
                e.Handled = true;
                return;
            }
            var menu = new MenuFlyout();
            var details = new MenuFlyoutItem { Text = "View details" };
            details.Click += (_,_) => { _lastFocusedItem=focus; Frame.Navigate(typeof(DetailsPage),item); };
            menu.Items.Add(details);
            var save = new MenuFlyoutItem { Text = PrototypeSettings.IsInLibrary(item.Id) ? "Remove from library" : "Add to library" };
            save.Click += async (_,_) => {
                try
                {
                    PrototypeSettings.ToggleLibrary(item);
                    UpdateFeaturedLibrary();
                    if (LibraryPanel.Visibility == Visibility.Visible) RefreshLibrary();
                    await AccountLibrarySync.SyncChangeAsync(_accountClient);
                }
                catch (Exception) { await ShowErrorAsync("Library","Could not save this change."); }
            };
            menu.Items.Add(save);
            var search = new MenuFlyoutItem { Text="Search for this title" };
            search.Click += async (_,_)=>{ SearchBox.Text=item.Name; await SearchAsync(); };
            menu.Items.Add(search);
            menu.ShowAt(focus); e.Handled=true; return;
        }
        if (e.Key is not (VirtualKey.GamepadLeftTrigger or VirtualKey.GamepadRightTrigger)) return;
        int delta = e.Key == VirtualKey.GamepadRightTrigger ? 1 : -1;
        if (HomePanel.Visibility == Visibility.Visible)
        {
            var headers = InstalledHomeShelves.Children.OfType<StackPanel>().Select(p=>p.Children.OfType<Button>().First()).ToList();
            if (ContinueWatchingShelf.Visibility == Visibility.Visible) headers.Insert(0,ContinueWatchingHeader);
            if (FeaturedHero.Visibility == Visibility.Visible) headers.Insert(0,FeaturedPlayButton);
            int current = headers.FindIndex(b=>ReferenceEquals(b,focus));
            for (DependencyObject? node=focus;node != null && current < 0;node=VisualTreeHelper.GetParent(node))
            {
                if (node is GridView grid && GetSectionHeader(grid) is {} header) current=headers.IndexOf(header);
                if (ReferenceEquals(node,FeaturedHero)) current=0;
            }
            if (current>=0 && current+delta>=0 && current+delta<headers.Count)
                e.Handled=headers[current+delta].Focus(FocusState.Keyboard);
        }
        else if (focus is GridViewItem poster && DiscoverPanel.Visibility==Visibility.Visible)
        {
            int index=DiscoverGrid.IndexFromContainer(poster);
            if (index<0) return;
            int target=Math.Clamp(index+delta*TvLayout.GetDiscoverGridColumnCount(DiscoverGrid.ActualWidth),0,DiscoverGrid.Items.Count-1);
            DiscoverGrid.ScrollIntoView(DiscoverGrid.Items[target]);
            DiscoverGrid.UpdateLayout();
            if (DiscoverGrid.ContainerFromIndex(target) is Control next) e.Handled=next.Focus(FocusState.Keyboard);
        }
    }
}
