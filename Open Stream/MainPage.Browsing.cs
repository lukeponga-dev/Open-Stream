// Open Stream | GPL-3.0-only
using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using Open_Stream.Models;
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
    private static double ShelfWidth(double width) => Math.Clamp(width / Math.Max(1,Math.Ceiling(width/190)),136,190);

    private void AddPersonalShelves(IEnumerable<MetaItem> available)
    {
        var snapshot = PrototypeSettings.RecentTitles();
        var history = snapshot.Select(p => p.Item).ToList();
        var continuing = snapshot.Where(WatchHistoryMerge.IsResumable).Take(12).Select(w => (w.Item.Type,w.Item.Id)).ToHashSet();
        var recent = history.Where(i => !continuing.Contains((i.Type,i.Id))).Take(10).ToList();
        if (recent.Count > 0) AddHomeCatalogShelf(null,recent,"Recently watched");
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
            var menu = new MenuFlyout();
            var details = new MenuFlyoutItem { Text = "View details" };
            details.Click += (_,_) => { _lastFocusedItem=focus; Frame.Navigate(typeof(DetailsPage),item); };
            menu.Items.Add(details);
            var save = new MenuFlyoutItem { Text = PrototypeSettings.IsInLibrary(item.Id) ? "Remove from library" : "Add to library" };
            save.Click += async (_,_) => {
                try { PrototypeSettings.ToggleLibrary(item); if (LibraryPanel.Visibility == Visibility.Visible) RefreshLibrary(); }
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