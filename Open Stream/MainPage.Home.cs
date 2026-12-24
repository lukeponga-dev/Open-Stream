// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Open_Stream.Models;
using Open_Stream.ViewModels;
using Open_Stream.Controls;
using Open_Stream.Services;
using System.Threading;
using System.Threading.Tasks;
using Windows.ApplicationModel.DataTransfer;
using Windows.Media.SpeechRecognition;
using Windows.System;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Navigation;
namespace Open_Stream
{
    /// <summary>
    /// An empty page that can be used on its own or navigated to within a <see cref="Frame">.
    /// </summary>
    public sealed partial class MainPage : Page
    {
        private void AddFeaturedItems(IEnumerable<MetaItem> items)
        {
            foreach (var item in items.Where(i => !string.IsNullOrWhiteSpace(i.Background)).Take(4))
                if (!_featuredItems.Any(i => i.Id == item.Id && i.Type == item.Type))
                    _featuredItems.Add(item);
            if (_featuredItems.Count == 0 && items.FirstOrDefault() is MetaItem fallback)
                _featuredItems.Add(fallback);
            if (_featuredItem is null && _featuredItems.Count > 0)
                ShowFeatured(0, false);
        }

        private void RotateFeatured(object? sender, object e)
        {
            if (!_featuredActive || _featuredItems.Count < 2 || HomeShelves.Visibility != Visibility.Visible)
                return;
            for (var element = FocusManager.GetFocusedElement() as DependencyObject; element != null; element = VisualTreeHelper.GetParent(element))
                if (ReferenceEquals(element, FeaturedHero)) return;
            for (DependencyObject element = HomeShelves; element != null; element = VisualTreeHelper.GetParent(element))
                if (element is UIElement ui && ui.Visibility != Visibility.Visible) return;
            ShowFeatured((_featuredIndex + 1) % _featuredItems.Count, true);
        }

        private void ShowFeatured(int index, bool animate)
        {
            _featuredIndex = index;
            var featured = _featuredItems[index];
            _featuredItem = featured;
            _viewModel.Home.Title = featured.Name;
            _viewModel.Home.Metadata = string.Join("  |  ", new[] { featured.ReleaseInfo, featured.Type == "series" ? "Series" : "Movie", string.IsNullOrWhiteSpace(featured.ImdbRating) ? null : "Rating " + featured.ImdbRating }.Where(value => !string.IsNullOrWhiteSpace(value)));
            _viewModel.Home.Description = string.IsNullOrWhiteSpace(featured.Description) ? "Explore more from your configured add-ons." : featured.Description;
            FeaturedArtwork.Source = null;
            if (Uri.TryCreate(featured.Background ?? featured.Poster, UriKind.Absolute, out var artworkUri) &&
                (artworkUri.Scheme == Uri.UriSchemeHttp || artworkUri.Scheme == Uri.UriSchemeHttps))
                FeaturedArtwork.Source = new BitmapImage(artworkUri) { DecodePixelWidth = 1600 };
            FeaturedIndicators.Children.Clear();
            for (int i = 0; i < _featuredItems.Count; i++)
                FeaturedIndicators.Children.Add(new Windows.UI.Xaml.Shapes.Ellipse { Width = 10, Height = 10, Fill = new SolidColorBrush(i == index ? Windows.UI.Colors.White : Windows.UI.Colors.SlateGray) });
            if (animate)
            {
                var fade = new Windows.UI.Xaml.Media.Animation.DoubleAnimation { From = 0.25, To = 0.96, Duration = new Duration(TimeSpan.FromMilliseconds(350)), EnableDependentAnimation = true };
                Windows.UI.Xaml.Media.Animation.Storyboard.SetTarget(fade, FeaturedArtwork);
                Windows.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(fade, "Opacity");
                var storyboard = new Windows.UI.Xaml.Media.Animation.Storyboard();
                storyboard.Children.Add(fade);
                storyboard.Begin();
            }
        }

        /// <summary>
        /// Load the home catalog and populate the content shelves.
        /// </summary>
        private async Task LoadHomeAsync()
        {
            RefreshContinueWatching();
            BeginRequest("Loading public catalogs...");
            var request = _request!;
            HomeLoadingPanel.Visibility = ContinueWatchingGrid.Items.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            HomeShelves.Visibility = ContinueWatchingGrid.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            HomeUnavailablePanel.Visibility = Visibility.Collapsed;
            try
            {
                var movies = LoadShelfAsync("movie");
                var series = LoadShelfAsync("series");
                var counts = await Task.WhenAll(movies, series);
                request.Token.ThrowIfCancellationRequested();
                if (counts.All(count => count < 0))
                    throw new InvalidOperationException("Both catalogs are unavailable.");
                NetworkStatusText.Text = $"Loaded {counts.Sum(count => Math.Max(0, count))} catalog items" +
                    (counts.Any(count => count < 0) ? " · Some titles unavailable" : "");
                DiagnosticsService.Current.Info("catalog", NetworkStatusText.Text);

                async Task<int> LoadShelfAsync(string type)
                {
                    try
                    {
                        var items = await _client.GetCatalogAsync(type, cancellationToken: request.Token);
                        request.Token.ThrowIfCancellationRequested();
                        if (type == "movie")
                        {
                            ReplaceItems(MovieGrid, items.Take(8).ToList());
                            ReplaceItems(TrendingMoviesGrid, items.Skip(8).Take(8).ToList());
                            TrendingMoviesShelf.Visibility = TrendingMoviesGrid.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                        }
                        else
                        {
                            ReplaceItems(SeriesGrid, items.Take(12).ToList());
                            PopularSeriesShelf.Visibility = SeriesGrid.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                        }
                        AddFeaturedItems(items);
                        UpdateHomeGridColumns(ContentSurface.ActualWidth);
                        if (items.Count > 0)
                        {
                            HomeShelves.Visibility = Visibility.Visible;
                            HomeLoadingPanel.Visibility = Visibility.Collapsed;
                        }
                        return items.Count;
                    }
                    catch (OperationCanceledException) when (request.IsCancellationRequested) { throw; }
                    catch (Exception exception)
                    {
                        DiagnosticsService.Current.Warn("catalog", type + " catalog: " + exception.Message);
                        return -1;
                    }
                }
                var empty = MovieGrid.Items.Count + TrendingMoviesGrid.Items.Count + SeriesGrid.Items.Count + ContinueWatchingGrid.Items.Count == 0;
                HomeShelves.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                HomeUnavailablePanel.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                HomeStateTitle.Text = "No titles found yet";
                HomeStateText.Text = "Try refreshing the catalog in a moment.";
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                NetworkStatusText.Text = "Catalog unavailable";
                DiagnosticsService.Current.Error("catalog", exception.Message);
                HomeStateTitle.Text = "We couldn't load your movies and series";
                HomeStateText.Text = "Check your internet connection, then try again.";
                HomeUnavailablePanel.Visibility = Visibility.Visible;
                HomeShelves.Visibility = ContinueWatchingGrid.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (ContinueWatchingGrid.Items.Count > 0)
                {
                    HomeUnavailablePanel.Visibility = Visibility.Collapsed;
                    PageSubtitle.Text = "Your saved progress is available. Use Refresh to retry popular titles.";
                }
            }
            finally
            {
                // A newer navigation or refresh may already own _request. Only the
                // request that is still current may hide the shared loading state.
                if (ReferenceEquals(_request, request))
                {
                    HomeLoadingPanel.Visibility = Visibility.Collapsed;
                    EndRequest();
                }
            }
        }

        /// <summary>
        /// Configure poster containers as the virtualized list prepares or recycles them.
        /// </summary>
        private void PosterContainerChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
        {
            var container = args.ItemContainer;
            container.GotFocus -= PosterGotFocus;
            container.LostFocus -= PosterLostFocus;
            if (args.InRecycleQueue)
            {
                FindPosterCard(container)?.SetFocused(false);
                return;
            }
            container.GotFocus += PosterGotFocus;
            container.LostFocus += PosterLostFocus;
            container.XYFocusLeft = null;
            container.XYFocusRight = null;
            container.XYFocusUp = null;
            container.XYFocusDown = null;
            if (args.Item is MetaItem item)
                Windows.UI.Xaml.Automation.AutomationProperties.SetName(container, item.Name);
            if (args.Phase == 0) args.RegisterUpdateCallback(PosterContainerChanging);
            else if (ReferenceEquals(sender, MovieGrid) || ReferenceEquals(sender, TrendingMoviesGrid) ||
                     ReferenceEquals(sender, SeriesGrid) || ReferenceEquals(sender, DiscoverGrid) ||
                     ReferenceEquals(sender, LibraryGrid) || ReferenceEquals(sender, ContinueWatchingGrid))
                FindPosterCard(container)?.SetCardWidth(
                    TvLayout.GetHomeGridCardWidth(sender.ActualWidth), ReferenceEquals(sender, ContinueWatchingGrid));

            // Let the wrap panel handle movement between poster rows. Only the
            // first row returns to its section heading and the last row advances to
            // the next section, so D-pad navigation never skips an entire row.
            if (!ReferenceEquals(sender, ContinueWatchingGrid) &&
                GetSectionHeader(sender) is Button sectionHeader)
            {
                var columns = TvLayout.GetHomeGridColumnCount(sender.ActualWidth);
                var row = args.ItemIndex / columns;
                var lastRow = Math.Max(0, (sender.Items.Count - 1) / columns);
                if (row == 0) container.XYFocusUp = sectionHeader;
                if (row == lastRow) container.XYFocusDown = GetNextSectionHeader(sender);
                if (args.ItemIndex == 0) sectionHeader.XYFocusDown = container;
            }
            else if (ReferenceEquals(sender, ContinueWatchingGrid))
            {
                if (args.ItemIndex > 0 && sender.ContainerFromIndex(args.ItemIndex - 1) is Control previous)
                    container.XYFocusLeft = previous;
                if (args.ItemIndex + 1 < sender.Items.Count &&
                    sender.ContainerFromIndex(args.ItemIndex + 1) is Control next)
                    container.XYFocusRight = next;
            }

            if (args.ItemIndex == 0 &&
                (ReferenceEquals(sender, ContinueWatchingGrid) || ContinueWatchingGrid.Items.Count == 0))
            {
                var firstSection = ContinueWatchingGrid.Items.Count > 0
                    ? ContinueWatchingHeader : RecommendedHeader;
                FeaturedPlayButton.XYFocusDown = firstSection;
                FeaturedDetailsButton.XYFocusDown = firstSection;
            }

            if (args.Phase > 0)
                FindPosterCard(container)?.SetFocused(container.FocusState != FocusState.Unfocused);
        }

        /// <summary>
        /// Get section header.
        /// </summary>
        private Button? GetSectionHeader(ListViewBase grid)
        {
            if (ReferenceEquals(grid, ContinueWatchingGrid)) return ContinueWatchingHeader;
            if (ReferenceEquals(grid, MovieGrid)) return RecommendedHeader;
            if (ReferenceEquals(grid, TrendingMoviesGrid)) return TrendingMoviesHeader;
            if (ReferenceEquals(grid, SeriesGrid)) return PopularSeriesHeader;
            return null;
        }

        /// <summary>
        /// Get next section header.
        /// </summary>
        private Button? GetNextSectionHeader(ListViewBase grid)
        {
            if (ReferenceEquals(grid, ContinueWatchingGrid)) return RecommendedHeader;
            if (ReferenceEquals(grid, MovieGrid))
            {
                if (TrendingMoviesShelf.Visibility == Visibility.Visible) return TrendingMoviesHeader;
                if (PopularSeriesShelf.Visibility == Visibility.Visible) return PopularSeriesHeader;
            }
            if (ReferenceEquals(grid, TrendingMoviesGrid) && PopularSeriesShelf.Visibility == Visibility.Visible)
                return PopularSeriesHeader;
            return null;
        }

        /// <summary>
        /// Shelf size changed.
        /// </summary>
        private void ShelfSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var shelf = (GridView)sender;
            if (ReferenceEquals(shelf, ContinueWatchingGrid))
            {
                shelf.Height = 160;
                return;
            }

            UpdateHomeShelfLayout(shelf);
        }

        /// <summary>
        /// Update home shelf layout.
        /// </summary>
        // Results grids scroll independently, so resize their cards without forcing a shelf height.
        private void CatalogSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var grid = (GridView)sender;
            if (e.NewSize.Width <= 0) return;
            UpdateGridColumns(grid, e.NewSize.Width);
            var cardWidth = TvLayout.GetHomeGridCardWidth(e.NewSize.Width);
            for (var index = 0; index < grid.Items.Count; index++)
                if (grid.ContainerFromIndex(index) is DependencyObject container)
                    FindPosterCard(container)?.SetCardWidth(cardWidth);
        }

        private void UpdateHomeShelfLayout(GridView shelf)
        {
            var width = shelf.ActualWidth;
            if (!double.IsFinite(width) || width <= 0) return;

            var columns = TvLayout.GetHomeGridColumnCount(width);
            var cardWidth = TvLayout.GetHomeGridCardWidth(width);
            var panel = FindItemsWrapGrid(shelf);
            if (panel is not null)
                panel.MaximumRowsOrColumns = columns;

            // The parent ScrollViewer owns vertical scrolling. Size each GridView
            // for every wrapped row so its final posters are never clipped by a
            // fixed-height inner viewport.
            var rows = shelf.Items.Count == 0 ? 1 : (int)Math.Ceiling(shelf.Items.Count / (double)columns);
            var cardHeight = (cardWidth - 28) * 1.42 + 80;
            shelf.Height = rows * cardHeight + Math.Max(0, rows - 1) * 12 + 12;

            for (var index = 0; index < shelf.Items.Count; index++)
                if (shelf.ContainerFromIndex(index) is DependencyObject container)
                    FindPosterCard(container)?.SetCardWidth(cardWidth);
        }

        /// <summary>
        /// Update home grid columns.
        /// </summary>
        private void UpdateHomeGridColumns(double width)
        {
            foreach (var grid in new[] { MovieGrid, TrendingMoviesGrid, SeriesGrid })
            {
                var gridWidth = grid.ActualWidth > 0 ? grid.ActualWidth : width;
                UpdateGridColumns(grid, gridWidth);
                UpdateHomeShelfLayout(grid);
            }
        }

        /// <summary>
        /// Update grid columns.
        /// </summary>
        private static void UpdateGridColumns(GridView grid, double width)
        {
            var panel = FindItemsWrapGrid(grid);
            if (panel is not null)
                panel.MaximumRowsOrColumns = TvLayout.GetHomeGridColumnCount(width);
        }

        /// <summary>
        /// Find items wrap grid.
        /// </summary>
        private static ItemsWrapGrid? FindItemsWrapGrid(DependencyObject root)
        {
            if (root is ItemsWrapGrid panel) return panel;
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            {
                var result = FindItemsWrapGrid(VisualTreeHelper.GetChild(root, index));
                if (result is not null) return result;
            }
            return null;
        }

        /// <summary>
        /// Viewport size changed.
        /// </summary>
        private void ViewportSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var width = Math.Max(1, e.NewSize.Width);
            var height = Math.Max(1, e.NewSize.Height);
            var layout = TvLayout.GetViewportLayout(width, height);
            UpdateHomeGridColumns(width);
            var horizontalInset = layout.HorizontalInset;

            // Recalculate all safe areas from the effective viewport rather than
            // assuming a fixed desktop/1080p window. This also protects TV overscan.
            ContentSurface.Padding = new Thickness(horizontalInset, Math.Max(8, layout.VerticalInset * 0.45),
                horizontalInset, Math.Max(8, layout.VerticalInset * 0.45));

            HeaderActionsColumn.Width = layout.StackHeader ? new GridLength(0) : GridLength.Auto;
            Grid.SetColumn(HeaderActions, layout.StackHeader ? 0 : 1);
            Grid.SetRow(HeaderActions, layout.StackHeader ? 1 : 0);
            HeaderActions.Margin = layout.StackHeader ? new Thickness(0, 8, 0, 0) : new Thickness(0, 4, 0, 0);
            HeaderText.Margin = layout.StackHeader ? new Thickness(0) : new Thickness(0, 0, 16, 0);

            PageSubtitle.Visibility = height < 560 ? Visibility.Collapsed : Visibility.Visible;

            // Avoid leaving controller focus on a navigation target that just hid.
            var focusedControl = FocusManager.GetFocusedElement() as Control;
            if (focusedControl is not null && focusedControl.Visibility != Visibility.Visible)
                Shell?.FocusContent();

            PageTitle.FontSize = Math.Clamp(width * 0.028, 25, height < 620 ? 32 : 44);
            PageTitle.LineHeight = PageTitle.FontSize * 1.3;
            PageSubtitle.FontSize = width < 1100 ? 14 : width < 1500 ? 16 : 19;
            FeaturedHero.Height = Math.Clamp(height * 0.36, 250, 390);
            FeaturedTitleText.FontSize = Math.Clamp(width * 0.032, 28, 48);
            FeaturedDescriptionText.FontSize = width < 1000 ? 14 : 17;

            var contentWidth = Math.Max(1, width - horizontalInset * 2);
            var compactSearch = contentWidth < 620;
            Grid.SetColumnSpan(SearchBox, compactSearch ? 4 : 1);
            foreach (var button in new[] { SearchSubmitButton, KeyboardButton, VoiceSearchButton })
            {
                Grid.SetRow(button, compactSearch ? 1 : 0);
                button.Margin = new Thickness(compactSearch ? 8 : 10, compactSearch ? 8 : 0, 0, 0);
            }
            // Reflow category shortcuts into rows instead of shrinking their labels.
            var categoryColumns = contentWidth >= 960 ? 6 : contentWidth >= 580 ? 3 : 2;
            DiscoverCategoryGrid.RowSpacing = 10;
            while (DiscoverCategoryGrid.RowDefinitions.Count < 3)
                DiscoverCategoryGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var index = 0; index < DiscoverCategoryGrid.ColumnDefinitions.Count; index++)
                DiscoverCategoryGrid.ColumnDefinitions[index].Width = index < categoryColumns
                    ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            var categories = new[] { DiscoverAllCategoryButton, DiscoverMoviesCategoryButton, DiscoverSeriesCategoryButton,
                DiscoverAnimeCategoryButton, DiscoverDocsCategoryButton, DiscoverKidsCategoryButton };
            for (var index = 0; index < categories.Length; index++)
            {
                Grid.SetColumn(categories[index], index % categoryColumns);
                Grid.SetRow(categories[index], index / categoryColumns);
            }
            FeaturedPlayButton.Width = Math.Min(190, Math.Max(1, (contentWidth - 64) / 2));
            FeaturedDetailsButton.Width = Math.Min(160, Math.Max(1, (contentWidth - 64) / 2));
            // Stack setting labels and values in compact windows, retaining the same controls and bindings.
            var compactSettings = contentWidth < 720;
            StreamingSettingsGrid.ColumnSpacing = compactSettings ? 0 : 24;
            StreamingSettingsGrid.RowSpacing = compactSettings ? 8 : 18;
            StreamingSettingsGrid.ColumnDefinitions[0].Width = compactSettings ? new GridLength(1, GridUnitType.Star) : new GridLength(300);
            StreamingSettingsGrid.ColumnDefinitions[1].Width = compactSettings ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
            StreamingSettingsGrid.ColumnDefinitions[2].Width = compactSettings ? new GridLength(0) : GridLength.Auto;
            var settingRows = compactSettings ? 13 : 6;
            while (StreamingSettingsGrid.RowDefinitions.Count < settingRows)
                StreamingSettingsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (var index = 0; index < StreamingSettingsGrid.Children.Count; index++)
            {
                var child = (FrameworkElement)StreamingSettingsGrid.Children[index];
                Grid.SetRow(child, compactSettings ? index : Math.Min(5, index / 2));
                Grid.SetColumn(child, compactSettings ? 0 : index == 12 ? 2 : index % 2);
                if (child is TextBlock label) label.TextWrapping = TextWrapping.Wrap;
            }
            while (StreamingSettingsGrid.RowDefinitions.Count > settingRows)
                StreamingSettingsGrid.RowDefinitions.RemoveAt(StreamingSettingsGrid.RowDefinitions.Count - 1);
            var stackCollections = contentWidth < 620;
            DiscoverBrowseActions.RowSpacing = stackCollections ? 16 : 0;
            Grid.SetColumnSpan(DiscoverMovieCollectionButton, stackCollections ? 2 : 1);
            Grid.SetColumn(DiscoverSeriesCollectionButton, stackCollections ? 0 : 1);
            Grid.SetColumnSpan(DiscoverSeriesCollectionButton, stackCollections ? 2 : 1);
            Grid.SetRow(DiscoverSeriesCollectionButton, stackCollections ? 1 : 0);
            SearchKeyboardPanel.MaxHeight = Math.Max(90, Math.Min(260, height * 0.34));

            // The hero remains prominent without consuming the entire short window.
            FeaturedHero.Height = Math.Clamp(height * 0.36, 250, 390);
            FeaturedTitleText.FontSize = Math.Clamp(width * 0.032, 25, 44);
            FeaturedDescriptionText.Visibility = height < 620 || contentWidth < 520 ? Visibility.Collapsed : Visibility.Visible;
            // Avoid carousel indicators overlapping the title or actions on small windows.
            FeaturedIndicators.Visibility = contentWidth < 580 ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// Find poster card.
        /// </summary>
        private static PosterCard? FindPosterCard(DependencyObject root)
        {
            if (root is PosterCard card) return card;
            for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
            {
                var found = FindPosterCard(VisualTreeHelper.GetChild(root, index));
                if (found is not null) return found;
            }
            return null;
        }

        /// <summary>
        /// Poster got focus.
        /// </summary>
        private async void PosterGotFocus(object sender, RoutedEventArgs e)
        {
            var card = FindPosterCard((DependencyObject)sender);
            if (card?.Item is not MetaItem item) return;
            _focusedCard?.SetFocused(false);
            _focusedCard = card;
            card.SetFocused(true);
            _posterRequest?.Cancel();
            var request = new CancellationTokenSource();
            _posterRequest = request;
            var key = $"{item.Type}/{item.Id}";
            try
            {
                if (!_metadataCache.TryGetValue(key, out var details))
                {
                    if (!string.IsNullOrWhiteSpace(item.Runtime) && !string.IsNullOrWhiteSpace(item.ImdbRating)) details = item;
                    else
                    {
                        await Task.Delay(300, request.Token);
                        details = await _client.GetMetaAsync(item.Type, item.Id, request.Token) ?? item;
                    }
                    request.Token.ThrowIfCancellationRequested();
                    _metadataCache.Set(key, details);
                }
                if (card.IsPosterFocused && ReferenceEquals(card.Item, item))
                {
                    card.SetDetails(details);
                    Windows.UI.Xaml.Automation.AutomationProperties.SetHelpText((DependencyObject)sender, details.CardMetadata);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception exception) { DiagnosticsService.Current.Warn("poster", exception.Message); }
            finally
            {
                if (ReferenceEquals(_posterRequest, request)) _posterRequest = null;
                request.Dispose();
            }
        }

        /// <summary>
        /// Poster lost focus.
        /// </summary>
        private void PosterLostFocus(object sender, RoutedEventArgs e)
        {
            var card = FindPosterCard((DependencyObject)sender);
            card?.SetFocused(false);
            if (ReferenceEquals(_focusedCard, card))
            {
                _posterRequest?.Cancel();
                _focusedCard = null;
            }
        }

        /// <summary>
        /// Poster animations changed.
        /// </summary>
        private void PosterAnimationsChanged(object sender, RoutedEventArgs e)
        {
            PrototypeSettings.SetPosterAnimationsEnabled(((ToggleSwitch)sender).IsOn);
            _focusedCard?.SetFocused(true);
        }

        /// <summary>
        /// Retry home.
        /// </summary>
        private async void RetryHome(object sender, RoutedEventArgs e) => await LoadHomeAsync();

        /// <summary>
        /// Populate the native item collection directly to avoid marshaling a managed collection as ItemsSource.
        /// </summary>
        private static void ReplaceItems(ItemsControl control, System.Collections.IEnumerable items)
        {
            control.ItemsSource = null;
            control.Items.Clear();
            foreach (var item in items) control.Items.Add(item);
        }

        /// <summary>
        /// Rebuild the resume shelf from saved playback progress.
        /// </summary>
        private void RefreshContinueWatching()
        {
            // Attach real playback history for the compact horizontal dashboard cards.
            // The progress attachment is UI-only (JsonIgnore), not persisted with catalog metadata.
            var items = PrototypeSettings.GetWatchHistory().Select(progress =>
            {
                progress.Item.WatchProgress = progress;
                return progress.Item;
            }).ToList();
            ReplaceItems(ContinueWatchingGrid, items);
            ContinueWatchingShelf.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            // Local history remains available even when the public catalog is offline.
            if (items.Count > 0 && HomeLoadingPanel.Visibility != Visibility.Visible)
            {
                HomeShelves.Visibility = Visibility.Visible;
                HomeUnavailablePanel.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Open featured item.
        /// </summary>
        private void OpenFeaturedItem(object sender, RoutedEventArgs e)
        {
            if (_featuredItem is null) return;
            _lastFocusedItem = FocusManager.GetFocusedElement() as Control;
            Frame.Navigate(typeof(DetailsPage), _featuredItem);
        }

        /// <summary>
        /// Open item.
        /// </summary>
        private void OpenItem(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is not MetaItem item) return;
            _lastFocusedItem = FocusManager.GetFocusedElement() as Control;
            Frame.Navigate(typeof(DetailsPage), item);
        }

    }
}
