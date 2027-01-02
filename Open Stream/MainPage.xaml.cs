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
        // Keep section state alive for the lifetime of the cached page.
        private readonly MainViewModel _viewModel = new();
        // Compiled XAML bindings read stable section state directly under Native AOT.
        private MainViewModel ViewModel => _viewModel;
        private readonly StremioAddonClient _client = new();
        private readonly StremioAccountClient _accountClient = new();
        private bool _canManageAccountAddons = true;
        private readonly StremioStreamingServiceClient _streamingServiceClient = new();
        private CancellationTokenSource? _request;
        private CancellationTokenSource? _serverRequest;
        private CancellationTokenSource? _posterRequest;
        private CancellationTokenSource? _voiceRequest;
        private PosterCard? _focusedCard;
        private MetaItem? _featuredItem; 
        private readonly DispatcherTimer _clockTimer = new() { Interval = TimeSpan.FromSeconds(15) };
        private readonly DispatcherTimer _featuredTimer = new() { Interval = TimeSpan.FromSeconds(8) };
        private readonly List<MetaItem> _featuredItems = new();
        private int _featuredIndex;
        private bool _featuredActive;
        private CancellationTokenSource? _homeCatalogRequest, _filterRequest, _browseRequest;
        private string? _homeCatalogKey, _filterKey, _filterLoadingKey;
        private Task? _filterLoadTask;
        private bool _updatingFilters, _browseHasMore;
        private int _browseOffset;
        private DiscoverCatalogOption? _activeBrowse;
        private string? _activeGenre;
        private int _discoverVersion;
        private List<string> _discoverTypes = new();
        private List<DiscoverCatalogOption> _visibleCatalogs = new();
        private DiscoverCatalogOption? SelectedCatalog => _visibleCatalogs.ElementAtOrDefault(DiscoverCatalogPicker.SelectedIndex);
        private IReadOnlyList<DiscoverCatalogOption> _browseCatalogs = Array.Empty<DiscoverCatalogOption>();

        private void AddFeaturedItems(IEnumerable<MetaItem> items)
        {
            var previousCount = _featuredItems.Count;
            foreach (var item in items.Where(i => !string.IsNullOrWhiteSpace(i.Background)).Take(4).Take(Math.Max(0, 8 - _featuredItems.Count)))
                if (!_featuredItems.Any(i => i.Id == item.Id && i.Type == item.Type))
                    _featuredItems.Add(item);
            if (_featuredItems.Count == 0 && items.FirstOrDefault() is MetaItem fallback)
                _featuredItems.Add(fallback);
            if (_featuredItem is null && _featuredItems.Count > 0)
                ShowFeatured(0, false);
            else if (_featuredItems.Count != previousCount)
                UpdateFeaturedNavigation();
        }

        private void RotateFeatured(object? sender, object e)
        {
            if (Experience.On("Motion")) return;
            if (!_featuredActive || _featuredItems.Count < 2 || FeaturedHero.Visibility != Visibility.Visible || HomePanel.Visibility != Visibility.Visible || HomeShelves.Visibility != Visibility.Visible)
                return;
            for (var element = FocusManager.GetFocusedElement() as DependencyObject; element != null; element = VisualTreeHelper.GetParent(element))
                if (ReferenceEquals(element, FeaturedHero)) return;
            for (DependencyObject element = HomeShelves; element != null; element = VisualTreeHelper.GetParent(element))
                if (element is UIElement ui && ui.Visibility != Visibility.Visible) return;
            MoveFeatured(1);
        }

        private void PreviousFeatured(object sender, RoutedEventArgs e) => MoveFeatured(-1);

        private void NextFeatured(object sender, RoutedEventArgs e) => MoveFeatured(1);

        private void MoveFeatured(int direction)
        {
            var count = _featuredItems.Count;
            if (count < 2) return;

            ShowFeatured((_featuredIndex + direction + count) % count, true);
            // Give the new title a full interval before automatic rotation resumes.
            if (_featuredActive)
            {
                _featuredTimer.Stop();
                _featuredTimer.Start();
            }
        }

        private void UpdateFeaturedNavigation()
        {
            FeaturedNavigation.Visibility = FeaturedHero.ActualWidth >= (App.IsXbox ? 610 : 840) && _featuredItems.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            FeaturedIndicators.Children.Clear();
            for (int i = 0; i < _featuredItems.Count; i++)
                FeaturedIndicators.Children.Add(new Border {
                    Width = i == _featuredIndex ? 24 : 7, Height = 7, CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(i == _featuredIndex ? Windows.UI.Colors.White : Windows.UI.Color.FromArgb(135,230,220,255))
                });
        }

        private void ShowFeatured(int index, bool animate)
        {
            _featuredIndex = index;
            var featured = _featuredItems[index];
            _featuredItem = featured;
            _viewModel.Home.Title = featured.Name.ToUpperInvariant();
            UpdateFeaturedLibrary();
            _viewModel.Home.Metadata = string.Join("  |  ", new[] { featured.ReleaseInfo, featured.Runtime, featured.Type == "series" ? "Series" : "Movie", string.IsNullOrWhiteSpace(featured.ImdbRating) ? null : "Rating " + featured.ImdbRating, string.Join(", ", (featured.Genres ?? new()).Take(3)) }.Where(value => !string.IsNullOrWhiteSpace(value)));
            _viewModel.Home.Description = featured.Description ?? "";
            FeaturedArtwork.Stretch = string.IsNullOrWhiteSpace(featured.Background) ? Stretch.Uniform : Stretch.UniformToFill;
            FeaturedArtwork.Source = null;
            if (Uri.TryCreate(featured.Background ?? featured.Poster, UriKind.Absolute, out var artworkUri) &&
                (artworkUri.Scheme == Uri.UriSchemeHttp || artworkUri.Scheme == Uri.UriSchemeHttps))
                FeaturedArtwork.Source = new BitmapImage(artworkUri) { DecodePixelWidth = 1600 };
            SettingsArtwork.Visibility = FeaturedArtwork.Source == null ? Visibility.Collapsed : Visibility.Visible;
            UpdateFeaturedNavigation();
            if (animate && !Experience.On("Motion"))
            {
                var fade = new Windows.UI.Xaml.Media.Animation.DoubleAnimation { From = 0.25, To = 0.96, Duration = new Duration(TimeSpan.FromMilliseconds(350)), EnableDependentAnimation = true };
                Windows.UI.Xaml.Media.Animation.Storyboard.SetTarget(fade, FeaturedArtwork);
                Windows.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(fade, "Opacity");
                var storyboard = new Windows.UI.Xaml.Media.Animation.Storyboard();
                storyboard.Children.Add(fade);
                storyboard.Begin();
            }
        }

        // Assign a typed ImageSource to avoid runtime conversion of URL strings in XAML.
        private void ContinuePosterChanged(FrameworkElement sender, DataContextChangedEventArgs e) => SetContinuePoster(sender as Image, e.NewValue as MetaItem);

        private void ContinuePosterLoaded(object sender, RoutedEventArgs e) => SetContinuePoster(sender as Image, (sender as Image)?.DataContext as MetaItem);

        private static void SetContinuePoster(Image? image, MetaItem? item)
        {
            if (image is null) return;
            image.Source = null;
            if (item != null &&
                Uri.TryCreate(item.Poster, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                image.Source = new BitmapImage(uri) { DecodePixelWidth = 240 };
        }
        private readonly BoundedCache<string, MetaItem> _metadataCache = new(100, TimeSpan.FromMinutes(30));
        private bool _startupCompleted;
        private Button? _firstKeyboardKey;
        private readonly DispatcherTimer _memoryTimer = new() { Interval = TimeSpan.FromSeconds(2) };
        private Control? _lastFocusedItem;
        private GridView? _returnGrid;
        private MetaItem? _returnTitle;
        private bool _isSignedIn;
        private bool _isSyncing;
        private bool _discoverHasResults;
        private readonly Dictionary<string, AddonManifest> _addonMetadata = new(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _addonMetadataFailures = new(StringComparer.OrdinalIgnoreCase);
        private CancellationTokenSource? _addonMetadataRequest;

        public ObservableCollection<DiagnosticEntry> Diagnostics => DiagnosticsService.Current.Entries;

        /// <summary>
        /// Initialize the discovery interface, loading placeholders and page event handlers.
        /// </summary>
        public MainPage()
        {
            try
            {
                InitializeComponent();
                DataContext = _viewModel;

                AddonUrlsBox.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(AddonUrlsBoxKeyDown), true);
                AddonSyncAccountButton.XYFocusRight = AddProviderButton;
                AddonSyncAccountButton.XYFocusDown = AddonCards;
                AddProviderButton.XYFocusLeft = AddonSyncAccountButton;
                AddProviderButton.XYFocusDown = AddonCards;
                AddonUrlsBox.XYFocusDown = SaveProvidersButton;
                SaveProvidersButton.XYFocusUp = AddonUrlsBox;
                SaveProvidersButton.XYFocusRight = SyncProvidersButton;
                SyncProvidersButton.XYFocusUp = AddonUrlsBox;
                SyncProvidersButton.XYFocusLeft = SaveProvidersButton;
                AddonUrlsBox.Text = "";

                UpdateAddonSummary();
                StreamingServiceUrlBox.Text = PrototypeSettings.GetStreamingServiceUrlText();
                _viewModel.Settings.ServerHost = Uri.TryCreate(StreamingServiceUrlBox.Text, UriKind.Absolute, out var savedServer) ? savedServer.Host : "None";
                SelectComboItem(StreamingCacheCombo, PrototypeSettings.GetStreamingCache());
                SelectComboItem(RemoteHttpsCombo, PrototypeSettings.GetRemoteHttpsMode());
                SelectComboItem(TorrentProfileCombo, PrototypeSettings.GetTorrentProfile());
                PosterAnimationsToggle.IsOn = PrototypeSettings.GetPosterAnimationsEnabled();
                LoadInterfaceSettings();

                BuildSearchKeyboard();
                for (int i = 0; i < 8; i++)
                {
                    MovieSkeletons.Items.Add(i.ToString());
                    SeriesSkeletons.Items.Add(i.ToString());
                }
                _memoryTimer.Tick += (_, _) => UpdateMemory();
                NavigationCacheMode = NavigationCacheMode.Required;
                Loaded += PageLoaded;
                LayoutRoot.PreviewKeyDown += HandleDashboardKeys;
                Unloaded += (_,_) => _pulse?.Stop();
                _featuredTimer.Tick += RotateFeatured;
                _clockTimer.Tick += (_, _) => HomeClock.Text = DateTime.Now.ToString("t");
                Unloaded += (_, _) => { _featuredActive = false; _featuredTimer.Stop(); _clockTimer.Stop(); };
            }
            catch (Exception ex)
            {
                App.WriteStartupCrash("MainPage.ctor", ex);
                throw;
            }
        }

        /// <summary>
        /// Handle page activation and initialize the current navigation context.
        /// </summary>
        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            _featuredActive = true; _featuredTimer.Start();
            HomeClock.Text = DateTime.Now.ToString("t");
            _clockTimer.Start();
            UpdateFeaturedLibrary();
            RefreshContinueWatching();
            // Home stays cached while Details is open; resume an interrupted catalogue load.
            if (HomePanel.Visibility == Visibility.Visible && _homeCatalogKey is null && _homeCatalogRequest is null)
                _ = LoadHomeAsync();
            // Details can add or remove saved titles while this page is cached.
            // Keep unchanged item containers intact so controller focus can be restored.
            if (LibraryPanel.Visibility == Visibility.Visible)
                RefreshLibrary(preserveUnchangedItems: true);
            // Returning from Details/Player should restore the last content position.
            // If that virtualized control has been recycled, fall back to the Home tab
            // instead of leaving gamepad focus on a detached element.
            if (_returnGrid is {} grid && _returnTitle is {} original)
            {
                _returnGrid = null;
                _returnTitle = null;
                var match = grid.Items.OfType<MetaItem>().FirstOrDefault(i => i.Id == original.Id && i.Type == original.Type);
                if (match != null)
                {
                    grid.ScrollIntoView(match);
                    grid.UpdateLayout();
                    if (grid.ContainerFromItem(match) is Control target && target.Focus(FocusState.Keyboard)) return;
                }
                _lastFocusedItem = null;
            }
            if (_lastFocusedItem is not null && _lastFocusedItem.IsEnabled &&
                _lastFocusedItem.Visibility == Visibility.Visible &&
                _lastFocusedItem.Focus(FocusState.Programmatic))
                return;

            _lastFocusedItem = null;
            Shell?.FocusContent();
        }

        /// <summary>
        /// Handle page deactivation and release page-specific work.
        /// </summary>
        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _request?.Cancel();
            // Keep Home and Discover catalogue work alive on the cached page so returning is instant.
            _browseRequest?.Cancel();
            _serverRequest?.Cancel();
            _posterRequest?.Cancel();
            _resumeArtworkRequest?.Cancel();
            _voiceRequest?.Cancel();
            _featuredActive = false; _featuredTimer.Stop();
            _clockTimer.Stop();
            base.OnNavigatedFrom(e);
        }

        /// <summary>
        /// Page loaded.
        /// </summary>
        private async void PageLoaded(object sender, RoutedEventArgs e)
        {
            if (_startupCompleted) return;
            _startupCompleted = true;
            ApplyLanguage();
            Shell?.FocusContent();
            _ = LoadHomeAsync();
            // Xbox can browse without a server. Only contact it on demand.
            if (PrototypeSettings.GetStreamingServiceUrl() is null)
            {
                ShowDevicePlayback();
            }
            else if (App.IsXbox)
            {
                ServerConnectionState.Text = "Not checked";
                StreamingServiceStatus.Text = "Remote server selected. Choose Use remote server to test it or Play on this device to switch back.";
            }
            else
            {
                _ = CheckSavedServerAsync();
            }
            var cachedProfile = PrototypeSettings.GetProfileCache();
            _isSyncing = true;
            try
            {
                var session = await _accountClient.RestoreSessionAsync();
                if (session is not null)
                {
                    SetAccountStatus($"Signed in as {session.Email}. Session verified by Stremio.", AccountStatus.Success);
                    var user = session.User!;
                    ActivateAccount(user, session.Email, cachedProfile?.Id == user.Id ? cachedProfile.AddonCount : 0);
                    await SyncAccountAddonsAsync(session.AuthKey, user.Id, CancellationToken.None);
                }
                else
                {
                    SetAccountStatus("Not signed in", AccountStatus.Neutral);
                    UpdateAccountNavigation(false);
                }
            }
            catch (Exception exception)
            {
                SetAccountStatus("Startup account sync failed. Check your connection, then try Sync add-ons.", AccountStatus.Error);
                DiagnosticsService.Current.Warn("account", "Startup account sync failed: " + exception.Message);
            }
            finally { _isSyncing = false; }
        }

        /// <summary>
        /// Load the home catalog and populate the content shelves.
        /// </summary>
        // Configuration keys stay in memory and include the active profile.
        private static string CatalogConfigurationKey() => (PrototypeSettings.ActiveAccountId ?? "local") + "|" +
            string.Join("|", PrototypeSettings.GetStreamAddons().Concat(PrototypeSettings.GetMetadataAddons())
                .Select(a => a.ManifestUri.AbsoluteUri));

        private async Task<IReadOnlyList<DiscoverCatalogOption>> GetInstalledCatalogsAsync(CancellationToken token)
        {
            var removed = PrototypeSettings.GetRemovedAddonUrls();
            var addons = PrototypeSettings.GetStreamAddons().Concat(PrototypeSettings.GetMetadataAddons())
                .Where(a => !removed.Contains(a.ManifestUri.AbsoluteUri.TrimEnd('/')))
                .GroupBy(a => a.ManifestUri.AbsoluteUri, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
            using var limit = new SemaphoreSlim(6);
            var tasks = addons.Select(async addon =>
            {
                await limit.WaitAsync(token);
                try
                {
                    var manifest = await _client.GetManifestAsync(addon.ManifestUri, token);
                    // Search-only catalogues cannot be browsed without a search term.
                    return manifest.Catalogs.Where(c => !string.IsNullOrWhiteSpace(c.Id) &&
                        !string.IsNullOrWhiteSpace(c.Type) && StremioAddonClient.SupportsResource(manifest, "catalog", c.Type, c.Id) &&
                        !c.Extra.Any(e => e.IsRequired && e.Name != "genre" && e.Name != "skip") &&
                        !c.Extra.Any(e => e.IsRequired && e.Name == "genre" && e.Options.Count == 0))
                        .Select(c => new DiscoverCatalogOption(addon, c, manifest.Name)).ToList();
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    DiagnosticsService.Current.Warn("catalog", "Provider unavailable: " + ex.GetType().Name);
                    return new List<DiscoverCatalogOption>();
                }
                finally { limit.Release(); }
            });
            return (await Task.WhenAll(tasks)).SelectMany(c => c).ToList();
        }

        private async Task LoadHomeAsync(bool force = false)
        {
            RefreshContinueWatching();
            var key = CatalogConfigurationKey();
            if (!force && _homeCatalogKey == key) return;
            _homeCatalogRequest?.Cancel();
            var request = new CancellationTokenSource();
            _homeCatalogRequest = request;
            _homeCatalogKey = null;
            if (force) StremioAddonClient.ClearResourceCache();
            var keepShelves = InstalledHomeShelves.Children.Count > 0;
            if (!keepShelves)
            {
                _featuredItems.Clear();
                SettingsArtwork.Visibility = Visibility.Collapsed;
                _featuredItem = null;
                _featuredIndex = 0;
                UpdateFeaturedNavigation();
                FeaturedHero.Visibility = Visibility.Collapsed;
            }
            HomeLoadingPanel.Visibility = keepShelves || ContinueWatchingGrid.Items.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
            HomeShelves.Visibility = keepShelves || ContinueWatchingGrid.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            HomeUnavailablePanel.Visibility = Visibility.Collapsed;
            UpdateMotion();
            try
            {
                var catalogs = await GetInstalledCatalogsAsync(request.Token);
                using var limit = new SemaphoreSlim(6);
                var pending = catalogs.Select(option => FetchHomeCatalogAsync(option, force, limit, request.Token)).ToList();
                var rows = new List<(DiscoverCatalogOption Option, IReadOnlyList<MetaItem> Items)>();
                while (pending.Count > 0)
                {
                    var finished = await Task.WhenAny(pending);
                    pending.Remove(finished);
                    rows.Add(await finished);
                    request.Token.ThrowIfCancellationRequested();
                    if (key != CatalogConfigurationKey()) return;
                    // Show each finished catalogue immediately instead of waiting for the slowest provider.
                    PublishHomeRows(rows, catalogs.Count, complete: false);
                }
                request.Token.ThrowIfCancellationRequested();
                if (key != CatalogConfigurationKey()) return;
                PublishHomeRows(rows, catalogs.Count, complete: true);
                NetworkStatusText.Text = $"Loaded {rows.Count(r => r.Items.Count > 0)} catalogues";
                if (rows.All(r => r.Items.Count > 0) || catalogs.Count == 0) _homeCatalogKey = key;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                DiagnosticsService.Current.Warn("catalog", "Home refresh failed: " + ex.GetType().Name);
                HomeUnavailablePanel.Visibility = ContinueWatchingGrid.Items.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
                HomeStateTitle.Text = "Couldn't load catalogues";
                HomeStateText.Text = "Check your connection and try again.";
            }
            finally
            {
                if (ReferenceEquals(_homeCatalogRequest, request))
                {
                    _homeCatalogRequest = null;
                    _pulse?.Stop();
                    HomeLoadingPanel.Visibility = Visibility.Collapsed;
                    if (App.IsXbox && HomePanel.Visibility == Visibility.Visible &&
                        (FocusManager.GetFocusedElement() is null || HomeLoadingPanel.FocusState != FocusState.Unfocused))
                        Shell?.FocusContent();
                }
                request.Dispose();
            }
        }

        private async Task<(DiscoverCatalogOption Option, IReadOnlyList<MetaItem> Items)> FetchHomeCatalogAsync(
            DiscoverCatalogOption option, bool refresh, SemaphoreSlim limit, CancellationToken token)
        {
            await limit.WaitAsync(token);
            try
            {
                var genre = option.Catalog.Extra.FirstOrDefault(e => e.Name == "genre" && e.IsRequired)?.Options.FirstOrDefault();
                var items = await _client.GetProviderCatalogAsync(option, genre, cancellationToken: token, refresh: refresh);
                return (option, items.Take(12).ToList());
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                DiagnosticsService.Current.Warn("catalog", "Home catalogue unavailable: " + ex.GetType().Name);
                return (option, Array.Empty<MetaItem>());
            }
            finally { limit.Release(); }
        }

        private void PublishHomeRows(
            IReadOnlyList<(DiscoverCatalogOption Option, IReadOnlyList<MetaItem> Items)> rows,
            int catalogCount, bool complete)
        {
            // Spotlight preferences filter featured artwork, not the regular Home catalogues.
            var spotlightCatalogs = PrototypeSettings.GetSpotlightCatalogs();
            var spotlightEnabled = PrototypeSettings.GetSpotlightEnabled();
            var order = ShelfKeys("Order").ToList();
            var hidden = ShelfKeys("Hidden").ToHashSet();
            var visible = rows.Where(r => r.Items.Count > 0 && !hidden.Contains(r.Option.SelectionKey))
                .OrderBy(r => ShelfRank(order, r.Option.SelectionKey)).ToList();
            var trending = visible.Where(row => TrendingPriority(row.Option) > 0)
                .OrderByDescending(row => TrendingPriority(row.Option))
                .FirstOrDefault();
            var focusedShelf = FocusManager.GetFocusedElement() is DependencyObject focused &&
                InstalledHomeShelves.Children.OfType<StackPanel>().Any(shelf => IsDescendant(focused, shelf));
            if (!focusedShelf)
            {
                InstalledHomeShelves.Children.Clear();
                _featuredItems.Clear();
                _featuredItem = null;
                _featuredIndex = 0;
                if (trending.Option is not null)
                    AddHomeCatalogShelf(trending.Option, trending.Items, Caption("Trending Now"));
                if (complete)
                    AddRecommendations(visible.SelectMany(r => r.Items));
                foreach (var row in rows.Where(r => r.Items.Count > 0))
                {
                    // Spotlight is independent of hidden Home shelves.
                    if (spotlightEnabled && InterfacePreferences.IncludesCatalog(spotlightCatalogs, row.Option.SelectionKey))
                        AddFeaturedItems(row.Items);
                }
                foreach (var row in visible)
                    if (row.Option != trending.Option) AddHomeCatalogShelf(row.Option, row.Items);
                UpdateFeaturedNavigation();
            }
            else
            {
                var shown = InstalledHomeShelves.Children.OfType<StackPanel>()
                    .Select(shelf => shelf.Children.OfType<Button>().FirstOrDefault()?.Tag as DiscoverCatalogOption)
                    .Where(option => option is not null)
                    .Select(option => option!.SelectionKey)
                    .ToHashSet();
                foreach (var row in visible.Where(row => !shown.Contains(row.Option.SelectionKey)))
                    AddHomeCatalogShelf(row.Option, row.Items, row.Option == trending.Option ? Caption("Trending Now") : null);
            }
            var hasRows = InstalledHomeShelves.Children.Count > 0 || _featuredItems.Count > 0;
            var hasHistory = ContinueWatchingGrid.Items.Count > 0;
            FeaturedHero.Visibility = _featuredItems.Count > 0 && spotlightEnabled ? Visibility.Visible : Visibility.Collapsed;
            HomeShelves.Visibility = hasRows || hasHistory ? Visibility.Visible : Visibility.Collapsed;
            if (hasRows || hasHistory) HomeLoadingPanel.Visibility = Visibility.Collapsed;
            if (complete)
            {
                HomeUnavailablePanel.Visibility = hasRows || hasHistory ? Visibility.Collapsed : Visibility.Visible;
                HomeStateTitle.Text = hidden.Count > 0 && visible.Count == 0 ? "No visible shelves. Check Settings > Content." : catalogCount == 0 ? "No browseable catalogues" : "No titles available";
                HomeStateText.Text = catalogCount == 0
                    ? "Install an add-on with a catalogue to populate Home."
                    : "Try refreshing or check your installed add-ons and connection.";
            }
        }

        private static bool IsDescendant(DependencyObject node, DependencyObject ancestor)
        {
            for (DependencyObject? current = node; current is not null; current = VisualTreeHelper.GetParent(current))
                if (ReferenceEquals(current, ancestor)) return true;
            return false;
        }

        private void AddHomeCatalogShelf(DiscoverCatalogOption? option, IReadOnlyList<MetaItem> items, string? title = null)
        {
            // Keep the provider identity on the row so its header opens the same catalogue.
            var header = new Button
            {
                Content = title ?? option?.Label, Tag = option, HorizontalAlignment = HorizontalAlignment.Left,
                Style = (Style)Application.Current.Resources["HomeSectionHeaderButtonStyle"]
            };
            if (option != null) header.Click += OpenHomeCatalog;
            else header.Click += (_,_) => { if (header.XYFocusDown is Control first) first.Focus(FocusState.Keyboard); };
            var grid = new GridView
            {
                Tag = (object?)option ?? "personal", ItemsSource = items, Height = 220,
                ItemsPanel = (ItemsPanelTemplate)Resources["ContinueItemsPanel"],
                ItemTemplate = (DataTemplate)Resources["LandscapeTemplate"],
                ItemContainerStyle = (Style)Resources["ContinueWatchingItemStyle"],
                IsItemClickEnabled = true, SelectionMode = ListViewSelectionMode.None
            };
            ScrollViewer.SetHorizontalScrollMode(grid, ScrollMode.Enabled);
            ScrollViewer.SetHorizontalScrollBarVisibility(grid, App.IsXbox ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto);
            ScrollViewer.SetVerticalScrollMode(grid, ScrollMode.Disabled);
            grid.SizeChanged += ShelfSizeChanged;
            grid.ItemClick += OpenItem;
            grid.ContainerContentChanging += PosterContainerChanging;
            var shelf = new StackPanel();
            shelf.Children.Add(header);
            shelf.Children.Add(grid);
            InstalledHomeShelves.Children.Add(shelf);
            if (InstalledHomeShelves.Children.Count == 1 && ContinueWatchingGrid.Items.Count == 0)
                SetFeaturedDown(header);
        }

        private async void OpenHomeCatalog(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: DiscoverCatalogOption option }) return;
            await OpenDiscoverAsync(option);
        }

        /// <summary>
        /// Search.
        /// </summary>
        private async void Search(object sender, RoutedEventArgs e) => await SearchAsync();

        /// <summary>
        /// Search box key down.
        /// </summary>
        private async void SearchBoxKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                await SearchAsync();
            }
        }

        /// <summary>
        /// Main page key down.
        /// </summary>
        private void MainPageKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key is VirtualKey.GamepadLeftShoulder or VirtualKey.GamepadRightShoulder &&
                HomePanel.Visibility == Visibility.Visible && HomeShelves.Visibility == Visibility.Visible &&
                _featuredItems.Count > 1)
            {
                MoveFeatured(e.Key == VirtualKey.GamepadLeftShoulder ? -1 : 1);
                e.Handled = true;
                return;
            }

            if (e.Key != VirtualKey.GamepadY) return;
            e.Handled = true;
            OpenSection("Search");
        }

        internal bool FocusDiscoverContent()
        {
            if (DiscoverPanel.Visibility != Visibility.Visible) return false;
            if (SearchKeyboardPanel.Visibility == Visibility.Visible)
                return _firstKeyboardKey?.Focus(FocusState.Keyboard) == true;
            return DiscoverCatalogPicker.IsEnabled
                ? DiscoverCatalogPicker.Focus(FocusState.Keyboard)
                : DiscoverAddonsButton.Focus(FocusState.Keyboard);
        }

        private void DiscoverPreviewKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (SearchKeyboardPanel.Visibility == Visibility.Visible || DiscoverTypePicker.IsDropDownOpen ||
                DiscoverCatalogPicker.IsDropDownOpen || DiscoverGenrePicker.IsDropDownOpen) return;

            var focused = FocusManager.GetFocusedElement();
            if (e.Key is VirtualKey.GamepadLeftShoulder or VirtualKey.GamepadRightShoulder &&
                DiscoverCatalogPicker.IsEnabled && _visibleCatalogs.Count > 1 && focused is not TextBox)
            {
                int step = e.Key == VirtualKey.GamepadLeftShoulder ? -1 : 1;
                DiscoverCatalogPicker.Focus(FocusState.Keyboard);
                DiscoverCatalogPicker.SelectedIndex = (DiscoverCatalogPicker.SelectedIndex + step +
                    _visibleCatalogs.Count) % _visibleCatalogs.Count;
                e.Handled = true;
                return;
            }

            bool down = e.Key is VirtualKey.Down or VirtualKey.GamepadDPadDown or VirtualKey.GamepadLeftThumbstickDown;
            bool up = e.Key is VirtualKey.Up or VirtualKey.GamepadDPadUp or VirtualKey.GamepadLeftThumbstickUp;
            if ((!up && !down) || DiscoverGrid.Visibility != Visibility.Visible || DiscoverGrid.Items.Count == 0) return;

            // Preserve native navigation within wrapped filters and between poster rows.
            if (down && focused is ComboBox { Parent: StackPanel field } &&
                ReferenceEquals(field.Parent, DiscoverFilterGrid))
            {
                var last = DiscoverGenrePicker.IsEnabled ? DiscoverGenreField : DiscoverCatalogField;
                if (Grid.GetRow(field) == Grid.GetRow(last))
                    e.Handled = DiscoverGrid.Focus(FocusState.Keyboard);
                return;
            }
            if (up && ReferenceEquals(focused, DiscoverMoreButton))
            {
                e.Handled = DiscoverGrid.Focus(FocusState.Keyboard);
                return;
            }
            if (focused is not GridViewItem poster) return;
            int index = DiscoverGrid.IndexFromContainer(poster);
            if (index < 0) return;
            var edge = TvLayout.DiscoverRowEdges(index, DiscoverGrid.Items.Count, DiscoverGrid.ActualWidth);
            if (up && edge.First)
                e.Handled = FocusDiscoverContent();
            else if (down && edge.Last &&
                     DiscoverMoreButton.Visibility == Visibility.Visible)
                e.Handled = DiscoverMoreButton.Focus(FocusState.Keyboard);
        }

        private void SetDiscoverResultsVisible(bool visible)
        {
            _discoverHasResults = visible;
            DiscoverSuggestions.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
            DiscoverGrid.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            UpdatePreview();
        }

        /// <summary>
        /// Search asynchronously.
        /// </summary>
        private async Task SearchAsync()
        {
            _discoverVersion++;
            _browseRequest?.Cancel();
            _activeBrowse = null;
            _browseHasMore = false;
            DiscoverMoreButton.Visibility = Visibility.Collapsed;
            var query = SearchBox.Text.Trim();
            if (query.Length == 0)
            {
                DiscoverStatusText.Text = "Enter a movie or series title to search.";
                return;
            }
            Shell?.SelectSection("Discover");
            ShowPanel(DiscoverPanel, "Discover", "Find your next movie or series");
            SearchKeyboardPanel.Visibility = Visibility.Collapsed;
            SetDiscoverResultsVisible(true);
            HideInputPane();
            BeginRequest("Searching...");
            var request = _request!;
            DiscoverStatusText.Text = $"Searching for \"{query}\"...";
            DiscoverGrid.Items.Clear();
            UpdatePreview();
            try
            {
                // Show each catalogue as soon as it returns; the captured request identifies this search.
                var movies = _client.GetCatalogAsync("movie", search: query, cancellationToken: request.Token);
                var series = _client.GetCatalogAsync("series", search: query, cancellationToken: request.Token);
                var pending = new List<Task<IReadOnlyList<MetaItem>>> { movies, series };
                var combined = new List<MetaItem>();
                while (pending.Count > 0)
                {
                    var finished = await Task.WhenAny(pending);
                    pending.Remove(finished);
                    request.Token.ThrowIfCancellationRequested();
                    combined.AddRange(await finished);
                    ReplaceItems(DiscoverGrid, combined);
                    UpdatePreview();
                    DiscoverStatusText.Text = pending.Count == 0
                        ? (DiscoverGrid.Items.Count == 0
                            ? $"No matches for \"{query}\". Try another title or a shorter name."
                            : $"Results for \"{query}\"")
                        : $"Searching for \"{query}\"...";
                }
                NetworkStatusText.Text = $"{DiscoverGrid.Items.Count} search results";
                if (DiscoverGrid.Items.Count > 0) DiscoverGrid.Focus(FocusState.Programmatic);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                DiagnosticsService.Current.Error("search", exception.Message);
                DiscoverStatusText.Text = "Search couldn't connect. Check your internet connection and try again.";
            }
            finally
            {
                if (ReferenceEquals(_request, request)) EndRequest();
            }
        }

        /// <summary>
        /// Construct the on-screen keyboard for controller-driven search.
        /// </summary>
        private void BuildSearchKeyboard()
        {
            var keyStyle = ResolveStyle("KeyboardKeyButtonStyle");

            foreach (var keys in new[] { "1234567890", "QWERTYUIOP", "ASDFGHJKL", "ZXCVBNM" })
            {
                var row = new Grid();
                for (var index = 0; index < keys.Length; index++)
                {
                    row.ColumnDefinitions.Add(new ColumnDefinition());
                    var button = new Button
                    {
                        Content = keys[index].ToString(),
                        Tag = keys[index].ToString().ToLowerInvariant(),
                        HorizontalAlignment = HorizontalAlignment.Stretch,
                        Margin = new Thickness(3, 0, 3, 0)
                    };
                    if (keyStyle is not null) button.Style = keyStyle;
                    button.Click += SearchKeyboardKey;
                    Grid.SetColumn(button, index);
                    row.Children.Add(button);
                    _firstKeyboardKey ??= button;
                }
                KeyboardRows.Children.Add(row);
            }

            var actions = new Grid();
            var labels = new[] { "Space", "Delete", "Clear", "Done" };
            for (var index = 0; index < labels.Length; index++)
            {
                actions.ColumnDefinitions.Add(new ColumnDefinition());
                var button = new Button
                {
                    Content = labels[index],
                    Tag = labels[index],
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Margin = new Thickness(3, 0, 3, 0)
                };
                if (keyStyle is not null) button.Style = keyStyle;
                button.Click += SearchKeyboardKey;
                Grid.SetColumn(button, index);
                actions.Children.Add(button);
            }
            KeyboardRows.Children.Add(actions);
        }

        /// <summary>
        /// Resolve style.
        /// </summary>
        private Style? ResolveStyle(string key)
        {
            if (Resources.TryGetValue(key, out var pageRes) && pageRes is Style pageStyle)
                return pageStyle;

            if (Application.Current.Resources.TryGetValue(key, out var appRes) && appRes is Style appStyle)
                return appStyle;

            DiagnosticsService.Current.Warn("ui", $"Missing XAML style resource: {key}");
            return null;
        }

        private ShellPage? Shell => Frame?.Tag as ShellPage;

        /// <summary>
        /// Open section.
        /// </summary>
        internal void OpenSection(string section)
        {
            var args = new RoutedEventArgs();
            switch (section)
            {
                case "Home": ShowHome(this, args); break;
                case "Search":
                    if (DiscoverPanel.Visibility != Visibility.Visible) ShowDiscover(this, args);
                    SearchBox.Focus(FocusState.Keyboard);
                    break;
                case "Discover": _ = OpenDiscoverAsync(null); break;
                case "Library": ShowLibrary(this, args); break;
                case "Add-ons": ShowAddons(this, args); break;
                case "Profile": ShowAccount(this, args); break;
                case "Settings": ShowSettings(this, args); break;
            }
            Shell?.SelectSection(section);
        }

        /// <summary>
        /// Toggle search keyboard.
        /// </summary>
        private void ToggleSearchKeyboard(object sender, RoutedEventArgs e)
        {
            var opening = SearchKeyboardPanel.Visibility != Visibility.Visible;
            SearchKeyboardPanel.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
            DiscoverSuggestions.Visibility = opening || _discoverHasResults ? Visibility.Collapsed : Visibility.Visible;
            DiscoverGrid.Visibility = opening || !_discoverHasResults ? Visibility.Collapsed : Visibility.Visible;
            UpdatePreview();
            HideInputPane();
            if (opening) _firstKeyboardKey?.Focus(FocusState.Programmatic);
            else KeyboardButton.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Search keyboard key.
        /// </summary>
        private async void SearchKeyboardKey(object sender, RoutedEventArgs e)
        {
            var key = (string)((Button)sender).Tag;
            var start = SearchBox.SelectionStart;
            var length = SearchBox.SelectionLength;
            var text = SearchBox.Text;
            if (key == "Done") { await SearchAsync(); return; }
            if (key == "Clear") { SearchBox.Text = ""; return; }
            if (key == "Delete")
            {
                if (length == 0 && start > 0) { start--; length = 1; }
                SearchBox.Text = text.Remove(start, length);
                SearchBox.Select(start, 0);
                return;
            }
            var inserted = key == "Space" ? " " : key;
            SearchBox.Text = text.Remove(start, length).Insert(start, inserted);
            SearchBox.Select(start + inserted.Length, 0);
        }

        /// <summary>
        /// Voice search.
        /// </summary>
        private async void VoiceSearch(object sender, RoutedEventArgs e)
        {
            _voiceRequest?.Cancel();
            var request = new CancellationTokenSource();
            _voiceRequest = request;
            VoiceSearchButton.IsEnabled = false;
            SearchKeyboardPanel.Visibility = Visibility.Collapsed;
            SetDiscoverResultsVisible(_discoverHasResults);
            DiscoverStatusText.Text = "Say a movie or series title...";
            try
            {
                using var recognizer = new SpeechRecognizer();
                recognizer.Constraints.Add(new SpeechRecognitionTopicConstraint(SpeechRecognitionScenario.WebSearch, "titles"));
                recognizer.UIOptions.AudiblePrompt = "Say a movie or series title";
                recognizer.UIOptions.ExampleText = "For example, The Lord of the Rings";
                var compilation = await recognizer.CompileConstraintsAsync().AsTask(request.Token);
                if (compilation.Status != SpeechRecognitionResultStatus.Success)
                    throw new InvalidOperationException("Speech recognition is unavailable.");
                var result = await recognizer.RecognizeWithUIAsync().AsTask(request.Token);
                request.Token.ThrowIfCancellationRequested();
                if (result.Status == SpeechRecognitionResultStatus.Success && !string.IsNullOrWhiteSpace(result.Text))
                {
                    SearchBox.Text = result.Text;
                    _voiceRequest = null;
                    await SearchAsync();
                }
                else DiscoverStatusText.Text = "No title heard. Try Voice again or use Keyboard.";
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                DiagnosticsService.Current.Warn("voice-search", exception.Message);
                DiscoverStatusText.Text = "Voice search is unavailable. Check your microphone and speech permissions, or use Keyboard.";
            }
            finally
            {
                if (ReferenceEquals(_voiceRequest, request)) _voiceRequest = null;
                VoiceSearchButton.IsEnabled = true;
                request.Dispose();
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
            else if (sender.Tag is DiscoverCatalogOption or "personal" || ReferenceEquals(sender, DiscoverGrid) ||
                     ReferenceEquals(sender, LibraryGrid) || ReferenceEquals(sender, ContinueWatchingGrid))
                FindPosterCard(container)?.SetCardWidth(
                    ReferenceEquals(sender, DiscoverGrid) || ReferenceEquals(sender, LibraryGrid)
                        ? TvLayout.GetDiscoverGridCardWidth(sender.ActualWidth)
                        : ShelfWidth(sender.ActualWidth));

            // Let the wrap panel handle movement between poster rows. Only the
            // first row returns to its section heading and the last row advances to
            // the next section, so D-pad navigation never skips an entire row.
            if (sender.Tag is DiscoverCatalogOption or "personal" || ReferenceEquals(sender, ContinueWatchingGrid))
            {
                if (GetSectionHeader(sender) is Button header)
                {
                    container.XYFocusUp = header;
                    if (args.ItemIndex == 0) header.XYFocusDown = container;
                }
                container.XYFocusDown = GetNextSectionHeader(sender);
                if (args.ItemIndex == 0 && ReferenceEquals(sender, ContinueWatchingGrid))
                    SetFeaturedDown(ContinueWatchingHeader);
                return;
            }
            if (GetSectionHeader(sender) is Button sectionHeader)
            {
                var columns = TvLayout.GetHomeGridColumnCount(sender.ActualWidth);
                var row = args.ItemIndex / columns;
                var lastRow = Math.Max(0, (sender.Items.Count - 1) / columns);
                if (row == 0) container.XYFocusUp = sectionHeader;
                if (row == lastRow) container.XYFocusDown = GetNextSectionHeader(sender);
                if (args.ItemIndex == 0) sectionHeader.XYFocusDown = container;
            }
            if (args.Phase > 0)
                FindPosterCard(container)?.SetFocused(container.FocusState != FocusState.Unfocused);
        }

        private void SetFeaturedDown(Button? header)
        {
            FeaturedPlayButton.XYFocusDown = header;
            FeaturedLibraryButton.XYFocusDown = header;
            FeaturedDetailsButton.XYFocusDown = header;
            PreviousFeaturedButton.XYFocusDown = header;
            NextFeaturedButton.XYFocusDown = header;
        }

        /// <summary>
        /// Get section header.
        /// </summary>
        private Button? FirstHomeHeader() => InstalledHomeShelves.Children.OfType<StackPanel>()
            .FirstOrDefault()?.Children.OfType<Button>().FirstOrDefault();

        private Button? GetSectionHeader(ListViewBase grid)
        {
            if (ReferenceEquals(grid, ContinueWatchingGrid)) return ContinueWatchingHeader;
            return (grid.Parent as StackPanel)?.Children.OfType<Button>().FirstOrDefault();
        }

        private Button? GetNextSectionHeader(ListViewBase grid)
        {
            if (ReferenceEquals(grid, ContinueWatchingGrid)) return FirstHomeHeader();
            if (grid.Parent is not StackPanel shelf) return null;
            var index = InstalledHomeShelves.Children.IndexOf(shelf);
            return index >= 0 && index + 1 < InstalledHomeShelves.Children.Count &&
                InstalledHomeShelves.Children[index + 1] is StackPanel next
                ? next.Children.OfType<Button>().FirstOrDefault() : null;
        }

        /// <summary>
        /// Shelf size changed.
        /// </summary>
        private void ShelfSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.NewSize.Width != e.PreviousSize.Width) ResizeShelf((GridView)sender);
        }

        private void ResizeShelf(GridView shelf)
        {
            if (shelf.ActualWidth <= 0) return;
            var width = ShelfWidth(shelf.ActualWidth);
            shelf.Height = PosterCard.LandscapeHeight(width);
            for (var index = 0; index < shelf.Items.Count; index++)
                if (shelf.ContainerFromIndex(index) is DependencyObject container)
                    FindPosterCard(container)?.SetCardWidth(width);
        }

        // Results grids scroll independently, so resize their cards without forcing a shelf height.
        private void CatalogSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var grid = (GridView)sender;
            if (e.NewSize.Width <= 0) return;
            UpdateGridColumns(grid, e.NewSize.Width);
            var cardWidth = (ReferenceEquals(grid, DiscoverGrid) || ReferenceEquals(grid, LibraryGrid))
                ? TvLayout.GetDiscoverGridCardWidth(e.NewSize.Width)
                : TvLayout.GetHomeGridCardWidth(e.NewSize.Width);
            for (var index = 0; index < grid.Items.Count; index++)
                if (grid.ContainerFromIndex(index) is DependencyObject container)
                    FindPosterCard(container)?.SetCardWidth(cardWidth);
        }

        /// <summary>
        /// Update grid columns.
        /// </summary>
        private void UpdateGridColumns(GridView grid, double width)
        {
            var panel = FindItemsWrapGrid(grid);
            if (panel is not null)
            {
                if (ReferenceEquals(grid, DiscoverGrid) || ReferenceEquals(grid, LibraryGrid))
                {
                    // Match the wrap panel's measurements to the smaller Discover cards.
                    panel.ItemWidth = TvLayout.GetDiscoverGridCardWidth(width);
                    panel.MaximumRowsOrColumns = TvLayout.GetDiscoverGridColumnCount(width);
                }
                else
                    panel.MaximumRowsOrColumns = TvLayout.GetHomeGridColumnCount(width);
            }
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

        private void DiscoverPanelSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.NewSize.Height <= 0) return;

            // Measure against the space below the page heading. Reserve room for
            // posters and their labels even when the display uses TV scaling.
            var available = e.NewSize.Height;
            var resultsSpace = Math.Min(260, Math.Max(110, available * 0.48));
            UpdatePreview();
            DiscoverHeaderScroll.MaxHeight = Math.Max(60, available - resultsSpace - 94);
            DiscoverChips.Visibility = available < (App.IsXbox ? 450 : 335) ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>
        /// Viewport size changed.
        /// </summary>
        private void UpdateControllerStrip()
        {
            // Prioritise Select and Back at high zoom, then expose contextual actions.
            var space = LayoutRoot.ActualWidth - ContentSurface.Padding.Left - ContentSurface.Padding.Right;
            PromptStrip.Spacing = space < 560 ? 12 : 22;
            PromptY.Visibility = space >= 340 ? Visibility.Visible : Visibility.Collapsed;
            PromptX.Visibility = space >= 560 && (HomePanel.Visibility == Visibility.Visible ||
                DiscoverPanel.Visibility == Visibility.Visible || LibraryPanel.Visibility == Visibility.Visible)
                ? Visibility.Visible : Visibility.Collapsed;
            BottomControllerBar.Visibility = space < 208 || LayoutRoot.ActualHeight < 330 ? Visibility.Collapsed : Visibility.Visible;
        }

        private void ViewportSizeChanged(object sender, SizeChangedEventArgs e)
        {
            var width = Math.Max(1, e.NewSize.Width);
            var height = Math.Max(1, e.NewSize.Height);
            var layout = TvLayout.GetViewportLayout(width, height);
            var horizontalInset = App.IsXbox && Shell is { } shell ? shell.TvInsets.Right : layout.HorizontalInset;

            // Recalculate all safe areas from the effective viewport rather than
            // assuming a fixed desktop/1080p window. This also protects TV overscan.
            ContentSurface.Padding = new Thickness(horizontalInset, Math.Max(8, layout.VerticalInset * 0.45),
                horizontalInset, Math.Max(8, layout.VerticalInset * 0.45));
            if (App.IsXbox && Shell is { } tv)
            {
                ContentSurface.Padding = new Thickness(16, tv.TvInsets.Top, horizontalInset, tv.TvInsets.Bottom);
                ScrollViewer.SetHorizontalScrollBarVisibility(ContinueWatchingGrid, ScrollBarVisibility.Hidden);
                MainHeader.Margin = new Thickness(0, 0, 0, height < 620 ? 8 : 16);
                BottomControllerBar.Margin = new Thickness(0, 4, 0, 0);
                BottomControllerBar.Padding = new Thickness(2, 6, 2, 0);
            }

            HeaderActionsColumn.Width = layout.StackHeader ? new GridLength(0) : GridLength.Auto;
            Grid.SetColumn(HeaderActions, layout.StackHeader ? 0 : 1);
            Grid.SetRow(HeaderActions, layout.StackHeader ? 1 : 0);
            HeaderActions.Margin = layout.StackHeader ? new Thickness(0, 8, 0, 0) : new Thickness(0, 4, 0, 0);
            HeaderText.Margin = layout.StackHeader ? new Thickness(0) : new Thickness(0, 0, 16, 0);

            PageSubtitle.Visibility = height < (App.IsXbox ? 620 : 560) ? Visibility.Collapsed : Visibility.Visible;

            // Avoid leaving controller focus on a navigation target that just hid.
            var focusedControl = FocusManager.GetFocusedElement() as Control;
            if (focusedControl is not null && focusedControl.Visibility != Visibility.Visible)
                Shell?.FocusContent();

            PageTitle.FontSize = Math.Clamp(width * 0.028, 25, height < 620 ? 32 : 44);
            PageTitle.LineHeight = PageTitle.FontSize * 1.3;
            PageSubtitle.FontSize = width < 1100 ? 14 : width < 1500 ? 16 : 19;
            var contentWidth = Math.Max(1, width - ContentSurface.Padding.Left - ContentSurface.Padding.Right);
            // Reflow toolbar actions when space is limited.
            if (App.IsXbox && height < 620)
            {
                PageTitle.FontSize = 26;
                PageTitle.LineHeight = 34;
            }
            var inlineActions = contentWidth >= 720;
            Grid.SetColumn(DiscoverFilterActions, inlineActions ? 1 : 0);
            Grid.SetRow(DiscoverFilterActions, inlineActions ? 0 : 1);
            Grid.SetColumnSpan(SearchInputGrid, inlineActions ? 1 : 2);
            Grid.SetColumnSpan(DiscoverFilterActions, inlineActions ? 1 : 2);
            DiscoverToolbar.RowSpacing = inlineActions ? 0 : 6;
            var compactSearch = contentWidth < 480;
            Grid.SetColumnSpan(SearchBox, compactSearch ? 4 : 1);
            Grid.SetColumn(SearchSubmitButton, compactSearch ? 0 : 1);
            Grid.SetColumn(KeyboardButton, compactSearch ? 1 : 2);
            Grid.SetColumn(VoiceSearchButton, compactSearch ? 2 : 3);
            foreach (var button in new[] { SearchSubmitButton, KeyboardButton, VoiceSearchButton })
            {
                Grid.SetRow(button, compactSearch ? 1 : 0);
                button.Margin = new Thickness(0);
            }
            SearchInputGrid.ColumnSpacing = 8;
            SearchInputGrid.RowSpacing = compactSearch ? 6 : 0;

            // Arrange labelled filters in columns that fit the available width.
            var filterColumns = TvLayout.DiscoverColumns(contentWidth);
            DiscoverFilterGrid.ColumnSpacing = filterColumns == 1 ? 0 : 12;
            DiscoverFilterGrid.RowSpacing = 6;
            for (int i = 0; i < DiscoverFilterGrid.ColumnDefinitions.Count; i++)
                DiscoverFilterGrid.ColumnDefinitions[i].Width = i < filterColumns
                    ? new GridLength(filterColumns == 3 && i == 1 ? 2 : 1, GridUnitType.Star) : new GridLength(0);
            var fields = new[] { DiscoverTypeField, DiscoverCatalogField, DiscoverGenreField };
            for (int i = 0; i < fields.Length; i++)
            {
                Grid.SetColumn(fields[i], i % filterColumns);
                Grid.SetRow(fields[i], i / filterColumns);
            }
            DiscoverFilterActions.Orientation = contentWidth < 440 ? Orientation.Vertical : Orientation.Horizontal;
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
            SearchKeyboardPanel.MaxHeight = Math.Max(90, Math.Min(260, height * 0.34));

            // The hero remains prominent without consuming the entire short window.
            // Keep the poster art visible to the right and allow the action row to breathe.
            SpotlightCopy.MaxWidth = Math.Min(contentWidth, Math.Clamp(contentWidth * 0.54, 315, 800));
            SpotlightContent.Margin = contentWidth < 650 ? new Thickness(16,12,16,12) : new Thickness(24,12,24,12);
            UpdateAddonHeaderLayout(contentWidth);
            UpdateLibraryFilterLayout(contentWidth);
            UpdateControllerStrip();
        }

        // Stack add-on actions under the heading before the title and buttons collide.
        private void UpdateAddonHeaderLayout(double contentWidth)
        {
            if (AddonHeaderGrid is null || AddonHeaderActions is null) return;
            var stack = contentWidth < 700;
            AddonHeaderGrid.ColumnDefinitions[1].Width = stack ? new GridLength(0) : GridLength.Auto;
            Grid.SetColumn(AddonHeaderActions, stack ? 0 : 1);
            Grid.SetRow(AddonHeaderActions, stack ? 1 : 0);
            Grid.SetColumnSpan(AddonHeaderActions, stack ? 2 : 1);
            AddonHeaderActions.Orientation = contentWidth < 420 ? Orientation.Vertical : Orientation.Horizontal;
            AddonHeaderActions.HorizontalAlignment = stack ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
            AddonHeadingText.FontSize = contentWidth < 520 ? 28 : contentWidth < 800 ? 34 : 44;
            AddonsPanel.Margin = contentWidth < 520 ? new Thickness(8, 8, 8, 8) : new Thickness(18, 12, 18, 12);
        }

        // Keep library filters on one row when they fit, otherwise wrap onto extra rows.
        private void UpdateLibraryFilterLayout(double contentWidth)
        {
            if (LibraryFilterBar is null) return;
            var columns = contentWidth >= 720 ? 3 : contentWidth >= 420 ? 2 : 1;
            for (int i = 0; i < LibraryFilterBar.ColumnDefinitions.Count; i++)
                LibraryFilterBar.ColumnDefinitions[i].Width = i < columns
                    ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            var filters = new FrameworkElement[] { LibraryType, LibraryOrder, LibraryStateFilter };
            for (int i = 0; i < filters.Length; i++)
            {
                Grid.SetColumn(filters[i], i % columns);
                Grid.SetRow(filters[i], i / columns);
                Grid.SetColumnSpan(filters[i], columns == 2 && i == 2 ? 2 : 1);
            }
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
            var inDiscover = sender is GridViewItem tile && DiscoverGrid.IndexFromContainer(tile) >= 0;
            if (inDiscover) UpdatePreview(item);
            card.SetFocused(true);
            if (sender is GridViewItem poster && DiscoverGrid.IndexFromContainer(poster) is int index && index >= 0 &&
                index >= DiscoverGrid.Items.Count - TvLayout.GetDiscoverGridColumnCount(DiscoverGrid.ActualWidth))
                RequestMoreTitles();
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
                    if (inDiscover && ReferenceEquals(item, _previewItem)) UpdatePreview(item, details);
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
        private async void RetryHome(object sender, RoutedEventArgs e) => await LoadHomeAsync(force: true);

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
            LoadResumeArtwork(items);
            ContinueWatchingShelf.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            SetFeaturedDown(items.Count > 0 ? ContinueWatchingHeader : FirstHomeHeader());
            // Local history remains available even when the public catalog is offline.
            if (items.Count > 0 && HomeLoadingPanel.Visibility != Visibility.Visible)
            {
                HomeShelves.Visibility = Visibility.Visible;
                HomeUnavailablePanel.Visibility = Visibility.Collapsed;
            }
        }

        /// <summary>
        /// Show settings.
        /// </summary>
        private void ShowSettings(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Settings");
            LoadInterfaceSettings();
            DisplayPreferences(_preferencesIndex, false);
            ShowPanel(SettingsPanel, "Settings", "Theme, zoom and Spotlight are saved per profile on this device.");
        }

        /// <summary>
        /// Open featured item.
        /// </summary>
        private void OpenFeaturedItem(object sender, RoutedEventArgs e)
        {
            if (_featuredItem is null) return;
            _lastFocusedItem = FocusManager.GetFocusedElement() as Control;
            Frame.Navigate(typeof(DetailsPage), new DetailsPage.FeaturedRequest(_featuredItem, ReferenceEquals(sender, FeaturedPlayButton)));
        }

        /// <summary>
        /// Open item.
        /// </summary>
        private void OpenItem(object sender, ItemClickEventArgs e)
        {
            if (e.ClickedItem is not MetaItem item) return;
            _returnGrid = sender as GridView;
            _returnTitle = item;
            _lastFocusedItem = FocusManager.GetFocusedElement() as Control;
            if (ReferenceEquals(sender, ContinueWatchingGrid) && item.WatchProgress is { } progress)
                Frame.Navigate(typeof(DetailsPage), new DetailsPage.FeaturedRequest(item, true, progress.VideoId));
            else
                Frame.Navigate(typeof(DetailsPage), item);
        }

        /// <summary>
        /// Play direct url.
        /// </summary>
        private void PlayDirectUrl(object sender, RoutedEventArgs e)
        {
            if (!Uri.TryCreate(DirectUrlBox.Text.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                _ = ShowErrorAsync("Invalid media URL", "Enter an absolute HTTP or HTTPS URL.");
                return;
            }
            Frame.Navigate(typeof(PlayerPage), new PlaybackRequest(uri, "Playback lab", "Manual direct URL"));
        }

        /// <summary>
        /// Save addons.
        /// </summary>
        private async void SaveAddons(object sender, RoutedEventArgs e)
        {
            if (_isSyncing || !_canManageAccountAddons) return;
            var accountId = PrototypeSettings.ActiveAccountId;
            var input = AddonUrlsBox.Text.Trim();
            if (input.Length == 0)
            {
                AddonSaveStatus.Text = "Enter at least one HTTPS manifest URL.";
                return;
            }
            var candidates = PrototypeSettings.ParseStreamAddons(input);
            if (candidates.Count == 0)
            {
                AddonSaveStatus.Text = "Enter at least one HTTPS manifest URL.";
                return;
            }

            BeginRequest("Validating add-on manifests...");
            var request = _request!;
            var accepted = new List<AddonEndpoint>();
            try
            {
                foreach (var candidate in candidates)
                {
                    try
                    {
                        var manifest = await _client.GetManifestAsync(candidate.ManifestUri, request.Token);
                        request.Token.ThrowIfCancellationRequested();
                        if (!manifest.Resources.Any(resource =>
                                resource.ValueKind == System.Text.Json.JsonValueKind.String && (resource.GetString() is "stream" or "subtitles") ||
                                resource.ValueKind == System.Text.Json.JsonValueKind.Object &&
                                resource.TryGetProperty("name", out var name) && (name.GetString() is "stream" or "subtitles")))
                        {
                            DiagnosticsService.Current.Warn("settings", $"{manifest.Name} has no stream or subtitle resource");
                            continue;
                        }
                        accepted.Add(new AddonEndpoint(manifest.Name, candidate.ManifestUri));
                        _addonMetadata[candidate.ManifestUri.AbsoluteUri] = manifest;
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        DiagnosticsService.Current.Warn("settings", $"Rejected {candidate.ManifestUri.Host}: {exception.Message}");
                    }
                }

                request.Token.ThrowIfCancellationRequested();
                if (accepted.Count == 0)
                {
                    AddonSaveStatus.Text = "No valid stream or subtitle add-ons found. Your saved add-ons have been kept. See Diagnostics.";
                    return;
                }
                if (_isSyncing || accountId != PrototypeSettings.ActiveAccountId) return;
                foreach (var addon in accepted) PrototypeSettings.ClearRemovedAddon(addon.ManifestUri.AbsoluteUri);
                var existing = PrototypeSettings.GetStreamAddons();
                var combined = existing.Concat(accepted)
                    .GroupBy(addon => addon.ManifestUri.AbsoluteUri, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First()).ToList();
                PrototypeSettings.SetStreamAddons(combined);
                AddonUrlsBox.Text = "";
                AddonSaveStatus.Text = $"Saved {accepted.Count}: {string.Join(", ", accepted.Select(addon => addon.Name))}.";
                UpdateAddonSummary();
                RenderAddonCards();
                InvalidateCatalogues();
                DiagnosticsService.Current.Info("settings", $"Validated and saved {accepted.Count} stream add-ons");
            }
            catch (OperationCanceledException) { }
            finally
            {
                if (ReferenceEquals(_request, request)) EndRequest();
            }
        }

        /// <summary>
        /// Addon urls box key down.
        /// </summary>
        private void AddonUrlsBoxKeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == VirtualKey.GamepadDPadDown || e.Key == VirtualKey.GamepadLeftThumbstickDown)
            {
                e.Handled = true;
                SaveProvidersButton.Focus(FocusState.Programmatic);
            }
            else if (e.Key == VirtualKey.GamepadDPadLeft || e.Key == VirtualKey.GamepadLeftThumbstickLeft)
            {
                e.Handled = true;
                Shell?.FocusLeftRail();
            }
        }

        /// <summary>
        /// Select combo item.
        /// </summary>
        private static void SelectComboItem(ComboBox combo, string value)
        {
            combo.SelectedIndex = Math.Max(0, combo.Items.OfType<ComboBoxItem>()
                .ToList().FindIndex(item => string.Equals(item.Content?.ToString(), value, StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>
        /// Streaming cache changed.
        /// </summary>
        private void StreamingCacheChanged(object sender, SelectionChangedEventArgs e)
        {
            if (((ComboBox)sender).SelectedItem is ComboBoxItem item)
                PrototypeSettings.SetStreamingCache(item.Content?.ToString() ?? "2GB");
        }

        /// <summary>
        /// Remote https changed.
        /// </summary>
        private void RemoteHttpsChanged(object sender, SelectionChangedEventArgs e)
        {
            if (((ComboBox)sender).SelectedItem is ComboBoxItem item)
                PrototypeSettings.SetRemoteHttpsMode(item.Content?.ToString() ?? "Disabled");
        }

        /// <summary>
        /// Torrent profile changed.
        /// </summary>
        private void TorrentProfileChanged(object sender, SelectionChangedEventArgs e)
        {
            if (((ComboBox)sender).SelectedItem is ComboBoxItem item)
                PrototypeSettings.SetTorrentProfile(item.Content?.ToString() ?? "Default");
        }

        /// <summary>
        /// Copy streaming server url.
        /// </summary>
        private async void CopyStreamingServerUrl(object sender, RoutedEventArgs e)
        {
            var value = PrototypeSettings.GetStreamingServiceUrlText();
            if (string.IsNullOrWhiteSpace(value))
            {
                StreamingServiceStatus.Text = "No remote address saved. Local playback needs no URL.";
                return;
            }
            var package = new DataPackage();
            package.SetText(value);
            Clipboard.SetContent(package);
            await ShowErrorAsync("Streaming server URL", "The streaming server URL was copied to the clipboard.");
        }

        /// <summary>
        /// Save streaming service.
        /// </summary>
        private async void SaveStreamingService(object sender, RoutedEventArgs e)
        {
            if (!Uri.TryCreate(StreamingServiceUrlBox.Text.Trim(), UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
                !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            {
                StreamingServiceStatus.Text = "Enter an absolute HTTP or HTTPS compatible streaming service URL.";
                return;
            }

            await ConnectServerAsync(uri, save: true);
        }

        /// <summary>
        /// Check saved server asynchronously.
        /// </summary>
        private async Task CheckSavedServerAsync()
        {
            var uri = PrototypeSettings.GetStreamingServiceUrl();
            if (uri is null)
            {
                ShowDevicePlayback();
                return;
            }
            await ConnectServerAsync(uri, save: false);
        }

        /// <summary>
        /// Connect server asynchronously.
        /// </summary>
        private async Task ConnectServerAsync(Uri uri, bool save)
        {
            // A new attempt supersedes the previous one. This prevents a slow server
            // response from overwriting the status of a more recent connection.
            _serverRequest?.Cancel();
            var request = new CancellationTokenSource();
            _serverRequest = request;
            ConnectServerButton.IsEnabled = false;
            HomeReconnectButton.IsEnabled = false;
            HomeConnectionText.Text = "Connecting to playback server...";
            ServerConnectionState.Text = "Checking...";
            StreamingServiceStatus.Text = $"Connecting to {uri.Host}:{uri.Port}...";
            try
            {
                var version = await _streamingServiceClient.TestAsync(uri, request.Token);
                request.Token.ThrowIfCancellationRequested();
                // Persist a user-entered address only after it proves that it exposes
                // the Stremio Service settings endpoint.
                if (save) PrototypeSettings.SetStreamingServiceUrl(uri);
                StreamingServiceUrlBox.Text = PrototypeSettings.GetStreamingServiceUrlText();
                _viewModel.Settings.ServerHost = Uri.TryCreate(StreamingServiceUrlBox.Text, UriKind.Absolute, out var savedServer) ? savedServer.Host : "None";
                ServerConnectionState.Text = "Online";
                HomeConnectionNotice.Visibility = Visibility.Collapsed;
                StreamingServiceStatus.Text = $"Connected to {uri.Host}:{uri.Port} | Stremio {version}. Ready to stream.";
                DiagnosticsService.Current.Info("streaming-service", $"Connected to {uri.Host}");
            }
            catch (Exception) when (request.IsCancellationRequested) { }
            catch (Exception exception)
            {
                ServerConnectionState.Text = "Offline";
                if (PrototypeSettings.GetStreamingServiceUrl() is null)
                {
                    ShowDevicePlayback();
                    StreamingServiceStatus.Text = "Remote server unreachable. Playback stays on this device.";
                    return;
                }
                HomeConnectionText.Text = "Playback server offline";
                HomeReconnectButton.Content = "Reconnect";
                HomeConnectionNotice.Visibility = Visibility.Visible;
                StreamingServiceStatus.Text = $"Cannot reach {uri.Host}:{uri.Port}. You can keep browsing and reconnect later.";
                DiagnosticsService.Current.Warn("streaming-service", exception.Message);
            }
            finally
            {
                if (ReferenceEquals(_serverRequest, request))
                {
                    _serverRequest = null;
                    ConnectServerButton.IsEnabled = true;
                    HomeReconnectButton.IsEnabled = true;
                }
                request.Dispose();
            }
        }

        /// <summary>
        /// Disconnect server.
        /// </summary>
        private void DisconnectServer(object sender, RoutedEventArgs e)
        {
            _serverRequest?.Cancel();
            PrototypeSettings.ClearStreamingServiceUrl();
            StreamingServiceUrlBox.Text = "";
            UseDevicePlayback(sender, e);
        }

        private void UseDevicePlayback(object sender, RoutedEventArgs e)
        {
            _serverRequest?.Cancel();
            PrototypeSettings.UseDeviceTorrentEngine();
            ShowDevicePlayback();
        }

        private void ShowDevicePlayback()
        {
            var saved = PrototypeSettings.GetStreamingServiceUrlText();
            _viewModel.Settings.ServerHost = Uri.TryCreate(saved, UriKind.Absolute, out var endpoint) ? endpoint.Host : "None";
            ServerConnectionState.Text = App.IsXbox ? "This Xbox" : "This device";
            HomeConnectionNotice.Visibility = Visibility.Collapsed;
            StreamingServiceStatus.Text = "Built-in torrent engine selected. Choose a torrent to start playback.";
        }

        /// <summary>
        /// Show server.
        /// </summary>
        private void ShowServer(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Settings");
            ShowPanel(ServerPanel, "Streaming Service", "Connect your TV to your streaming server");
            StreamingServiceUrlBox.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Show connection details.
        /// </summary>
        private async void ShowConnectionDetails(object sender, RoutedEventArgs e)
        {
            await ShowErrorAsync("Playback server", PrototypeSettings.GetStreamingServiceUrl() is null
                ? "Torrent playback runs on this device. You can optionally select a remote server in Settings."
                : "Your playback server is offline. You can still browse movies, series, and your library. Check that your server is running, then choose Reconnect.");
        }

        /// <summary>
        /// Reconnect server.
        /// </summary>
        private async void ReconnectServer(object sender, RoutedEventArgs e)
        {
            var uri = PrototypeSettings.GetStreamingServiceUrl();
            if (uri is null) { ShowServer(sender, e); return; }
            await ConnectServerAsync(uri, save: false);
        }

        /// <summary>
        /// Sign in and sync.
        /// </summary>
        private async void SignInAndSync(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            if (string.IsNullOrWhiteSpace(AccountEmailBox.Text) || string.IsNullOrEmpty(AccountPasswordBox.Password))
            {
                SetAccountStatus("Enter your Stremio email and password.", AccountStatus.Error);
                return;
            }

            _isSyncing = true;
            BeginRequest("Signing in to Stremio...");
            var request = _request!;
            var cancellationToken = request.Token;
            try
            {
                var login = await _accountClient.LoginAsync(AccountEmailBox.Text, AccountPasswordBox.Password, cancellationToken);
                AccountPasswordBox.Password = "";
                var user = await VerifyLoginUserAsync(login, cancellationToken);
                ActivateAccount(user, string.IsNullOrWhiteSpace(user.Email) ? AccountEmailBox.Text : user.Email);
                SetAccountStatus($"Signed in as {AccountEmailBox.Text}. Syncing account...", AccountStatus.Neutral);
                SyncAddonsButton.IsEnabled = false;
                await SyncAccountAddonsAsync(login.AuthKey, user.Id, cancellationToken);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                AccountPasswordBox.Password = "";
                SetAccountStatus("Sign-in failed: " + exception.Message, AccountStatus.Error);
                DiagnosticsService.Current.Error("account", exception.Message);
            }
            finally { _isSyncing = false; SyncAddonsButton.IsEnabled = true; if (ReferenceEquals(_request, request)) EndRequest(); }
        }

        /// <summary>
        /// Sign in with facebook.
        /// </summary>
        private async void SignUpForStremio(object sender, RoutedEventArgs e)
        {
            try
            {
                if (await Launcher.LaunchUriAsync(new Uri("https://www.stremio.com/register")))
                    SetAccountStatus("Create your account in the browser, then return here to sign in.", AccountStatus.Neutral);
                else
                    SetAccountStatus("Open stremio.com/register on another device, then sign in here.", AccountStatus.Neutral);
            }
            catch (Exception)
            {
                SetAccountStatus("Open stremio.com/register on another device, then sign in here.", AccountStatus.Neutral);
            }
        }

        private async void SignInWithFacebook(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            _isSyncing = true;
            BeginRequest("Starting Facebook sign-in...");
            var request = _request!;
            var cancellationToken = request.Token;
            try
            {
                var attempt = _accountClient.CreateFacebookLoginAttempt();
                SetAccountStatus("Complete Facebook sign-in in Microsoft Edge, then return to this app.", AccountStatus.Neutral);
                if (!await Launcher.LaunchUriAsync(attempt.LoginUri))
                    throw new InvalidOperationException("Xbox could not open the Stremio Facebook sign-in page.");

                var login = await _accountClient.CompleteFacebookLoginAsync(attempt.State, cancellationToken);
                var user = await VerifyLoginUserAsync(login, cancellationToken);
                ActivateAccount(user, string.IsNullOrWhiteSpace(user.Email) ? "Facebook user" : user.Email);
                SetAccountStatus($"Signed in as {AccountEmailBox.Text}. Syncing account...", AccountStatus.Neutral);
                SyncAddonsButton.IsEnabled = false;
                await SyncAccountAddonsAsync(login.AuthKey, user.Id, cancellationToken);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                SetAccountStatus("Facebook sign-in failed: " + exception.Message, AccountStatus.Error);
                DiagnosticsService.Current.Error("account", exception.Message);
            }
            finally { _isSyncing = false; SyncAddonsButton.IsEnabled = true; if (ReferenceEquals(_request, request)) EndRequest(); }
        }

        /// <summary>
        /// Sync account addons.
        /// </summary>
        private async void SyncAccountAddons(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            var session = _accountClient.TryGetSession();
            if (session is null)
            {
                SetAccountStatus("Sign in first.", AccountStatus.Error);
                return;
            }

            BeginRequest("Syncing Stremio add-ons...");
            var request = _request!;
            var cancellationToken = request.Token;
            _isSyncing = true;
            SyncAddonsButton.IsEnabled = false;
            AddonSyncAccountButton.IsEnabled = false;
            try
            {
                var user = await _accountClient.GetUserAsync(session.AuthKey, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                var profile = PrototypeSettings.GetProfileCache();
                ActivateAccount(user, string.IsNullOrWhiteSpace(user.Email) ? session.Email : user.Email,
                    profile?.Id == user.Id ? profile.AddonCount : 0);
                await SyncAccountAddonsAsync(session.AuthKey, user.Id, cancellationToken);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                SetAccountStatus("Sync failed: " + exception.Message, AccountStatus.Error);
                if (AddonsPanel.Visibility == Visibility.Visible)
                    AddonSummaryText.Text = "Sync failed. Check your connection or sign in again.";
                DiagnosticsService.Current.Error("account", exception.Message);
            }
            finally { _isSyncing = false; SyncAddonsButton.IsEnabled = true; AddonSyncAccountButton.IsEnabled = true; if (ReferenceEquals(_request, request)) EndRequest(); }
        }

        /// <summary>
        /// Verify login user asynchronously.
        /// </summary>
        private async Task<StremioUser> VerifyLoginUserAsync(StremioLoginResult login, CancellationToken cancellationToken)
        {
            var user = login.User;
            if (user is null || string.IsNullOrWhiteSpace(user.Id))
                user = await _accountClient.GetUserAsync(login.AuthKey, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            return user;
        }

        /// <summary>
        /// Activate account.
        /// </summary>
        private void ActivateAccount(StremioUser user, string email, int addonCount = 0)
        {
            // Do not retain provider metadata or resume cards from a different profile.
            if (PrototypeSettings.ActiveAccountId != user.Id)
            {
                _addonMetadataRequest?.Cancel();
                _addonMetadata.Clear();
                _addonMetadataFailures.Clear();
                AddonUrlsBox.Text = "";
            }
            if (PrototypeSettings.ActiveAccountId != user.Id) InvalidateSpotlight();
            PrototypeSettings.ActiveAccountId = user.Id;
            LoadInterfaceSettings();
            _canManageAccountAddons = user.CanManageAddons;
            AddProviderButton.IsEnabled = _canManageAccountAddons;
            if (!_canManageAccountAddons) AddProviderForm.Visibility = Visibility.Collapsed;
            UpdateProfileDisplayName(user.ProfileName ?? (string.IsNullOrWhiteSpace(user.ParentId) ? "Main profile" : "Stremio profile"));
            ProfilePermissionText.Text = _canManageAccountAddons ? "Can manage add-ons" : "Add-ons are read-only for this profile";
            AccountEmailBox.Text = email;
            UpdateAccountNavigation(true, email, user.Id, addonCount, user.Avatar);
            RefreshAccountCollections();
            RefreshContinueWatching();
        }

        /// <summary>Discard catalogue state when the installed providers change.</summary>
        private void InvalidateCatalogues()
        {
            // Never retain catalogues from a removed add-on or a different profile.
            _homeCatalogKey = null;
            _filterKey = null;
            _homeCatalogRequest?.Cancel();
            _filterRequest?.Cancel();
            _browseRequest?.Cancel();
            if (HomePanel.Visibility == Visibility.Visible) _ = LoadHomeAsync();
        }

        /// <summary>Refresh account collections.</summary>
        private void RefreshAccountCollections()
        {
            UpdateAddonSummary();
            if (LibraryPanel.Visibility != Visibility.Visible) return;
            RefreshLibrary();
        }

        /// <summary>
        /// Sync account addons asynchronously.
        /// </summary>
        private async Task SyncAccountAddonsAsync(string authKey, string accountId, CancellationToken cancellationToken)
        {
            await AccountLibrarySync.SyncAsync(_accountClient, accountId, authKey, cancellationToken);
            if (PrototypeSettings.ActiveAccountId == accountId) RefreshContinueWatching();
            RefreshAccountCollections();

            var addonCount = await AccountAddonSync.SyncAsync(_accountClient, _client, accountId, authKey, cancellationToken,
                allowWrites: _canManageAccountAddons);
            InvalidateCatalogues();

            AddonUrlsBox.Text = "";
            UpdateAddonSummary();
            var profile = PrototypeSettings.GetProfileCache();
            UpdateAccountNavigation(true, AccountEmailBox.Text, accountId, addonCount, profile?.Avatar);
            SetAccountStatus($"Synced {addonCount} media add-on(s) and your library with Stremio.", AccountStatus.Success);
            DiagnosticsService.Current.Info("account", AccountStatusText.Text);
        }

        /// <summary>Show server-provided profiles and sync only the authenticated selection.</summary>
        private async void SwitchStremioProfile(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            _isSyncing = true;
            SwitchProfileButton.IsEnabled = false;
            SyncAddonsButton.IsEnabled = false;
            BeginRequest("Loading Stremio profiles...");
            var request = _request!;
            var cancellationToken = request.Token;
            try
            {
                var profiles = await _accountClient.GetProfilesAsync(cancellationToken);
                var choices = profiles.Where(profile => profile.Id != PrototypeSettings.ActiveAccountId && !profile.Locked).ToList();
                if (choices.Count == 0)
                {
                    SetAccountStatus("No other available Stremio profiles.", AccountStatus.Neutral);
                    return;
                }

                // Keep the native modal lifecycle (including Back/Cancel), but use full-width profile cards.
                var viewportWidth = Math.Max(320, LayoutRoot.ActualWidth);
                var dialogWidth = Math.Clamp(viewportWidth - 48, 272, 580);
                var rows = new StackPanel { Spacing = 10, Padding = new Thickness(4) };
                var pin = new PasswordBox
                {
                    Header = "Profile PIN",
                    PlaceholderText = "Enter your PIN",
                    Visibility = Visibility.Collapsed,
                    FontSize = 18
                };
                var stack = new StackPanel { Spacing = 16, HorizontalAlignment = HorizontalAlignment.Stretch };
                stack.Children.Add(new TextBlock
                {
                    Text = "Your library and add-ons will sync after switching.",
                    FontSize = 17,
                    Foreground = Services.ThemePalette.Brush("MutedTextBrush"),
                    TextWrapping = TextWrapping.Wrap
                });
                stack.Children.Add(new ScrollViewer
                {
                    Content = rows,
                    MaxHeight = Math.Clamp(LayoutRoot.ActualHeight * 0.36, 100, 340),
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollMode = ScrollMode.Disabled,
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                });
                stack.Children.Add(pin);
                var dialog = new ContentDialog
                {
                    Title = new TextBlock
                    {
                        Text = "Switch profile",
                        FontFamily = (FontFamily)Application.Current.Resources["HeadingFont"],
                        FontSize = 30,
                        FontWeight = Windows.UI.Text.FontWeights.SemiBold,
                        TextWrapping = TextWrapping.Wrap
                    },
                    // Leave the modal's outer host unconstrained so its native overlay centers the panel.
                    Content = stack,
                    Background = Services.ThemePalette.Brush("PanelBrush"),
                    BorderBrush = Services.ThemePalette.Brush("SubtleBorderBrush"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(18),
                    PrimaryButtonStyle = (Style)Resources["ProfilePickerConfirmStyle"],
                    CloseButtonStyle = (Style)Resources["ProfilePickerCancelStyle"],
                    PrimaryButtonText = "Switch and sync",
                    CloseButtonText = "Cancel",
                    IsPrimaryButtonEnabled = false
                };
                // Scope sizing and palette overrides to this dialog, not every app dialog.
                dialog.Resources["ContentDialogMinWidth"] = dialogWidth;
                dialog.Resources["ContentDialogMaxWidth"] = dialogWidth;
                dialog.Resources["ContentDialogBackground"] = dialog.Background;
                dialog.Resources["ContentDialogBorderBrush"] = dialog.BorderBrush;
                StremioProfileChoice? selected = null;
                RadioButton? firstCard = null;
                pin.PasswordChanged += (_, _) =>
                    dialog.IsPrimaryButtonEnabled = selected is not null &&
                        (!selected.HasPin || !string.IsNullOrWhiteSpace(pin.Password));

                foreach (var profile in choices)
                {
                    var labels = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
                    labels.Children.Add(new TextBlock
                    {
                        Text = profile.Name,
                        FontSize = 22,
                        FontWeight = Windows.UI.Text.FontWeights.SemiBold,
                        TextWrapping = TextWrapping.Wrap
                    });
                    if (profile.HasPin)
                    {
                        labels.Children.Add(new TextBlock
                        {
                            Text = "PIN required",
                            FontSize = 15,
                            Foreground = Services.ThemePalette.Brush("MutedTextBrush"),
                            TextWrapping = TextWrapping.Wrap
                        });
                    }

                    // A generous avatar and a readable name work at TV viewing distances.
                    var choiceRow = new Grid { ColumnSpacing = 14 };
                    choiceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    choiceRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    var initials = new TextBlock
                    {
                        Text = GetProfileInitials(profile.Name), FontSize = 23,
                        FontWeight = Windows.UI.Text.FontWeights.SemiBold,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                        Foreground = Services.ThemePalette.Brush("AccentTextBrush")
                    };
                    choiceRow.Children.Add(new Border
                    {
                        Width = 60, Height = 60, CornerRadius = new CornerRadius(30),
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = Services.ThemePalette.Brush("AccentSoftBrush"),
                        Child = initials
                    });
                    Grid.SetColumn(labels, 1);
                    choiceRow.Children.Add(labels);
                    var selector = new RadioButton
                    {
                        Content = choiceRow,
                        Style = (Style)Resources["ProfilePickerCardStyle"],
                        GroupName = "StremioProfileChoice"
                    };
                    firstCard ??= selector;
                    Windows.UI.Xaml.Automation.AutomationProperties.SetName(selector,
                        profile.Name + (profile.HasPin ? ", PIN required" : ""));
                    selector.Checked += (_, _) =>
                    {
                        selected = profile;
                        pin.Password = "";
                        pin.Visibility = profile.HasPin ? Visibility.Visible : Visibility.Collapsed;
                        dialog.IsPrimaryButtonEnabled = !profile.HasPin;
                    };
                    rows.Children.Add(selector);
                }

                // A single available profile can be preselected, but switching still requires explicit confirmation.
                if (choices.Count == 1 && firstCard is not null)
                    firstCard.IsChecked = true;
                dialog.Opened += (_, _) => firstCard?.Focus(FocusState.Programmatic);

                var result = await dialog.ShowAsync();
                var profilePin = pin.Password;
                pin.Password = "";
                if (result != ContentDialogResult.Primary || selected is null) return;
                cancellationToken.ThrowIfCancellationRequested();
                SetAccountStatus("Authenticating selected profile...", AccountStatus.Neutral);
                var session = await _accountClient.SwitchProfileAsync(selected.Id, profilePin, cancellationToken);
                // The service verifies identity before changing credentials; avoid a mixed account UI.
                ActivateAccount(session.User!, session.Email);
                UpdateProfileDisplayName(selected.Name);
                await SyncAccountAddonsAsync(session.AuthKey, session.User!.Id, cancellationToken);
            }
            catch (OperationCanceledException) { }
            catch (Exception)
            {
                // Do not log PINs, tokens or provider error bodies.
                SetAccountStatus("Could not switch or sync the profile. Check its PIN and connection, then try again.", AccountStatus.Error);
            }
            finally
            {
                _isSyncing = false;
                SwitchProfileButton.IsEnabled = true;
                SyncAddonsButton.IsEnabled = true;
                if (AccountPanel.Visibility == Visibility.Visible)
                    SwitchProfileButton.Focus(FocusState.Programmatic);
                if (ReferenceEquals(_request, request)) EndRequest();
            }
        }

        /// <summary>
        /// Sign out.
        /// </summary>
        private async void SignOut(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            var confirmation = new ContentDialog
            {
                Title = "Sign out of Stremio?",
                Content = "You will need to sign in again to sync your Stremio add-ons and library.",
                PrimaryButtonText = "Sign out",
                CloseButtonText = "Cancel"
            };
            if (await confirmation.ShowAsync() != ContentDialogResult.Primary || _isSyncing) return;
            _isSyncing = true;
            var session = _accountClient.TryGetSession();
            if (session is not null)
            {
                try { await _accountClient.LogoutAsync(session.AuthKey); }
                catch (Exception exception) { DiagnosticsService.Current.Warn("account", "Remote logout failed: " + exception.Message); }
            }
            AccountPasswordBox.Password = "";
            InvalidateSpotlight();
            PrototypeSettings.ActiveAccountId = null;
            LoadInterfaceSettings();
            PrototypeSettings.ClearProfileCache();
            _canManageAccountAddons = true;
            AddProviderButton.IsEnabled = true;
            UpdateProfileDisplayName("");
            ProfilePermissionText.Text = "";
            _addonMetadataRequest?.Cancel();
            _addonMetadata.Clear();
            _addonMetadataFailures.Clear();
            RefreshAccountCollections();
            RefreshContinueWatching();
            _isSyncing = false;
            UpdateAccountNavigation(false);
            SetAccountStatus("Signed out.", AccountStatus.Neutral);
            Shell?.SelectSection("Home");
            ShowPanel(HomePanel, "Home", "Pick up where you left off or find your next favourite");
            await LoadHomeAsync();
        }

        /// <summary>
        /// Show home.
        /// </summary>
        private async void ShowHome(object sender, RoutedEventArgs e)
        {
            RefreshContinueWatching();
            Shell?.SelectSection("Home");
            ShowPanel(HomePanel, "Home", "Pick up where you left off or find your next favourite");
            await LoadHomeAsync();
        }

        /// <summary>
        /// Show discover.
        /// </summary>
        private async void ShowDiscover(object sender, RoutedEventArgs e) => await OpenDiscoverAsync(null, search: true);

        private async Task OpenDiscoverAsync(DiscoverCatalogOption? requested, bool search = false)
        {
            int version = ++_discoverVersion;
            Shell?.SelectSection("Discover");
            ShowPanel(DiscoverPanel, "Discover", "LB / RB  Switch catalogue     Y  Search");
            SearchBox.Text = "";
            _browseRequest?.Cancel();
            SetDiscoverResultsVisible(false);
            DiscoverMoreButton.Visibility = Visibility.Collapsed;
            var loading = LoadDiscoverFiltersAsync();
            if (search) SearchBox.Focus(FocusState.Keyboard);
            else FocusDiscoverContent();
            await loading;
            if (version != _discoverVersion || _filterKey != CatalogConfigurationKey()) return;
            if (requested is not null)
                SelectDiscoverFilters(requested.SelectionKey, null);
            if (!search && ReferenceEquals(FocusManager.GetFocusedElement(), DiscoverAddonsButton))
                FocusDiscoverContent();
            await BrowseCatalogAsync(false, automatic: true);
        }

        private Task LoadDiscoverFiltersAsync()
        {
            var key = CatalogConfigurationKey();
            if (_filterKey == key) return Task.CompletedTask;
            if (_filterLoadingKey == key && _filterLoadTask is not null) return _filterLoadTask;
            _filterRequest?.Cancel();
            _filterKey = null;
            DiscoverTypePicker.IsEnabled = DiscoverCatalogPicker.IsEnabled = DiscoverGenrePicker.IsEnabled = false;
            BrowseCatalogButton.IsEnabled = false;
            _filterLoadingKey = key;
            return _filterLoadTask = LoadFiltersCoreAsync(key);
        }

        private async Task LoadFiltersCoreAsync(string key)
        {
            var request = new CancellationTokenSource();
            int version = _discoverVersion;
            _filterRequest = request;
            DiscoverStatusText.Text = "Loading installed catalogues...";
            try
            {
                var options = await GetInstalledCatalogsAsync(request.Token);
                request.Token.ThrowIfCancellationRequested();
                if (key != CatalogConfigurationKey()) return;
                _browseCatalogs = options;
                _discoverTypes = options.Select(o => o.Catalog.Type).Distinct().ToList();
                var saved = PrototypeSettings.DiscoverSelection?.Split('\n', 2);
                SelectDiscoverFilters(saved?.FirstOrDefault(), saved?.ElementAtOrDefault(1));
                DiscoverTypePicker.IsEnabled = DiscoverCatalogPicker.IsEnabled = options.Count > 0;
                _filterKey = options.Count > 0 ? key : null;
                if (options.Count == 0 && version == _discoverVersion)
                    DiscoverStatusText.Text = "No browseable catalogues found. Install an add-on or check its connection.";
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                DiagnosticsService.Current.Warn("discover", "Catalogue discovery failed: " + ex.GetType().Name);
                if (version == _discoverVersion) DiscoverStatusText.Text = "Couldn't load catalogues. Reopen Discover to retry.";
            }
            finally
            {
                if (ReferenceEquals(_filterRequest, request))
                {
                    _filterRequest = null;
                    _filterLoadingKey = null;
                    _filterLoadTask = null;
                }
                request.Dispose();
            }
        }

        private void SelectDiscoverFilters(string? key, string? genre)
        {
            var saved = _browseCatalogs.FirstOrDefault(o => o.SelectionKey == key);
            var choice = saved ?? _browseCatalogs.FirstOrDefault(o =>
                o.Catalog.Name?.Contains("popular", StringComparison.OrdinalIgnoreCase) == true ||
                o.Catalog.Id.Equals("popular", StringComparison.OrdinalIgnoreCase)) ?? _browseCatalogs.FirstOrDefault();
            _updatingFilters = true;
            try
            {
                DiscoverTypePicker.ItemsSource = _discoverTypes.Select(t => new DiscoverTypeOption(t).Label).ToList();
                DiscoverTypePicker.SelectedIndex = choice is null ? -1 : _discoverTypes.IndexOf(choice.Catalog.Type);
                UpdateCatalogPicker(choice);
                UpdateGenrePicker(saved is null ? null : genre);
            }
            finally { _updatingFilters = false; }
        }

        private void UpdateCatalogPicker(DiscoverCatalogOption? choice = null)
        {
            var type = _discoverTypes.ElementAtOrDefault(DiscoverTypePicker.SelectedIndex);
            _visibleCatalogs = _browseCatalogs.Where(o => o.Catalog.Type == type).ToList();
            DiscoverCatalogPicker.ItemsSource = _visibleCatalogs.Select(option => option.Label).ToList();
            DiscoverCatalogPicker.SelectedIndex = choice is not null ? _visibleCatalogs.IndexOf(choice)
                : _visibleCatalogs.Count > 0 ? 0 : -1;
        }

        private void UpdateGenrePicker(string? saved = null)
        {
            var option = SelectedCatalog;
            var extra = option?.Catalog.Extra.FirstOrDefault(e => e.Name == "genre");
            var genres = extra?.Options.Where(g => !string.IsNullOrWhiteSpace(g))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? new List<string>();
            bool years = DiscoverCatalogOption.UsesYears(genres);
            DiscoverGenreLabel.Text = years ? "Year" : "Genre";
            Windows.UI.Xaml.Automation.AutomationProperties.SetName(DiscoverGenrePicker, DiscoverGenreLabel.Text);
            DiscoverGenrePicker.IsEnabled = genres.Count > 0;
            if (extra?.IsRequired != true) genres.Insert(0, years ? "All years" : "All genres");
            DiscoverGenrePicker.ItemsSource = genres;
            DiscoverGenrePicker.SelectedIndex = genres.Count == 0 ? -1 :
                Math.Max(0, genres.FindIndex(g => g.Equals(saved, StringComparison.OrdinalIgnoreCase)));
            BrowseCatalogButton.IsEnabled = option is not null;
            RefreshDiscoverChips();
        }

        private void DiscoverTypeChanged(object sender, SelectionChangedEventArgs e) => ChangeFilters(true);
        private void DiscoverCatalogChanged(object sender, SelectionChangedEventArgs e) => ChangeFilters(false);

        private void ChangeFilters(bool typeChanged)
        {
            if (_updatingFilters) return;
            _updatingFilters = true;
            try
            {
                if (typeChanged) UpdateCatalogPicker();
                UpdateGenrePicker();
            }
            finally { _updatingFilters = false; }
            BrowseChangedFilters();
        }

        private void DiscoverGenreChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_updatingFilters) { MarkSelectedGenre(); BrowseChangedFilters(); }
        }

        private async void BrowseChangedFilters()
        {
            if (_filterKey != CatalogConfigurationKey() || SelectedCatalog is not { } option) return;
            _discoverVersion++;
            SearchBox.Text = "";
            var selection = option.SelectionKey + "\n" + DiscoverGenrePicker.SelectedItem;
            if (selection.Length < 4000) PrototypeSettings.DiscoverSelection = selection;
            await BrowseCatalogAsync(false, automatic: true);
        }

        private async void BrowseSelectedCatalog(object sender, RoutedEventArgs e) => await BrowseCatalogAsync(false);
        private async void BrowseMoreCatalog(object sender, RoutedEventArgs e) => await BrowseCatalogAsync(true);

        private async Task BrowseCatalogAsync(bool append, bool automatic = false)
        {
            var option = append ? _activeBrowse : SelectedCatalog;
            if (option is null) return;
            var genre = append ? _activeGenre : DiscoverGenrePicker.SelectedItem as string;
            var extra = option.Catalog.Extra.FirstOrDefault(e => e.Name == "genre");
            if (extra is null || extra.IsRequired == false && DiscoverGenrePicker.SelectedIndex == 0) genre = null;
            _browseRequest?.Cancel();
            var request = new CancellationTokenSource();
            _browseRequest = request;
            _request?.Cancel();
            if (!append)
            {
                _activeBrowse = option;
                _activeGenre = genre;
                _browseOffset = 0;
                DiscoverGrid.Items.Clear();
                UpdatePreview();
            }
            if (!automatic) SearchKeyboardPanel.Visibility = Visibility.Collapsed;
            SetDiscoverResultsVisible(true);
            if (append && DiscoverMoreButton.FocusState != FocusState.Unfocused)
                DiscoverGrid.Focus(FocusState.Keyboard);
            DiscoverMoreButton.Visibility = Visibility.Collapsed;
            DiscoverStatusText.Text = "Loading " + option.Label + "...";
            try
            {
                request.Token.ThrowIfCancellationRequested();
                var pageKey = (PrototypeSettings.ActiveAccountId, option.SelectionKey, genre, _browseOffset);
                if (!automatic || !_pageCache.TryGetValue(pageKey, out var items))
                {
                    items = (await _client.GetProviderCatalogAsync(option, genre, _browseOffset, request.Token, refresh: !automatic)).ToList();
                    request.Token.ThrowIfCancellationRequested();
                    if (items.Count > 0) _pageCache.Set(pageKey,items);
                }
                var existing = DiscoverGrid.Items.OfType<MetaItem>().Select(i => (i.Type, i.Id)).ToHashSet();
                var fresh = items.Where(i => existing.Add((i.Type, i.Id))).ToList();
                _browseOffset += items.Count;
                // Sort the combined result set without losing the user's current poster.
                if (append && fresh.Count > 0 && Experience.Get("Sort") is "Rating" or "Release year")
                {
                    var anchor = FocusManager.GetFocusedElement() as GridViewItem;
                    var original = anchor?.Content as MetaItem;
                    var merged = SortTitles(DiscoverGrid.Items.OfType<MetaItem>().Concat(fresh)).ToArray();
                    DiscoverGrid.Items.Clear();
                    UpdatePreview();
                    foreach (var item in merged) DiscoverGrid.Items.Add(item);
                    if (original != null && DiscoverGrid.Items.Contains(original))
                    {
                        DiscoverGrid.ScrollIntoView(original);
                        DiscoverGrid.UpdateLayout();
                        (DiscoverGrid.ContainerFromItem(original) as Control)?.Focus(FocusState.Keyboard);
                    }
                }
                else foreach (var item in SortTitles(fresh)) DiscoverGrid.Items.Add(item);
                _browseHasMore = fresh.Count > 0 && option.Catalog.Extra.Any(e => e.Name == "skip");
                DiscoverMoreButton.Visibility = _browseHasMore ? Visibility.Visible : Visibility.Collapsed;
                UpdatePreview();
                DiscoverStatusText.Text = DiscoverGrid.Items.Count == 0 ? "No titles found for this selection." :
                    option.Label + (genre is null ? "" : " · " + genre);
                if (!automatic && !append && DiscoverGrid.Items.Count > 0) DiscoverGrid.Focus(FocusState.Programmatic);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                DiagnosticsService.Current.Warn("discover", "Catalogue request failed: " + ex.GetType().Name);
                if (ReferenceEquals(_browseRequest, request))
                {
                    DiscoverStatusText.Text = "Could not load this catalogue. Try again or choose another.";
                    if (append) DiscoverMoreButton.Visibility = Visibility.Visible;
                }
            }
            finally
            {
                if (ReferenceEquals(_browseRequest, request)) _browseRequest = null;
                request.Dispose();
            }
        }

        /// <summary>
        /// Refresh the saved titles and their empty-state visibility from a single snapshot.
        /// </summary>
        private void RefreshLibrary(bool preserveUnchangedItems = false)
        {
            var items = LibraryResults();
            var unchanged = preserveUnchangedItems && LibraryGrid.Items.Count == items.Count &&
                LibraryGrid.Items.OfType<MetaItem>().Select(item => (item.Type, item.Id))
                    .SequenceEqual(items.Select(item => (item.Type, item.Id)));
            if (!unchanged)
                ReplaceItems(LibraryGrid, items);

            // The notice reflects the actual populated collection, including account sync and local edits.
            _viewModel.Library.UpdateItemCount(LibraryGrid.Items.Count);
        }

        /// <summary>
        /// Show library.
        /// </summary>
        private void ShowLibrary(object sender, RoutedEventArgs e)
        {
            RefreshLibrary();
            Shell?.SelectSection("Library");
            ShowPanel(LibraryPanel, "My library", "Titles saved locally on this device");
        }

        /// <summary>
        /// Show playback lab.
        /// </summary>
        private void ShowPlaybackLab(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Settings");
            ShowPanel(PlaybackLabPanel, "Playback lab", "Test a direct stream through the native media pipeline");
            DirectUrlBox.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Show addons.
        /// </summary>
        private void ShowAddons(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Add-ons");
            UpdateAddonSummary();
            ShowPanel(AddonsPanel, "Add-ons", "Manage your installed providers");
            RenderAddonCards();
            AddonSyncAccountButton.Focus(FocusState.Programmatic);
            _ = LoadAddonMetadataAsync();
        }

        /// <summary>
        /// Update addon summary.
        /// </summary>
        private void UpdateAddonSummary()
        {
            var addons = PrototypeSettings.GetStreamAddons();
            var installedCount = addons.Count + 1; // Include the built-in Cinemeta catalogue.
            AddonCountText.Text = $"{installedCount} Provider{(installedCount == 1 ? "" : "s")} Installed";
            if (AddonsPanel.Visibility == Visibility.Visible) RenderAddonCards();
        }

        /// <summary>
        /// Render addon cards.
        /// </summary>
        private void RenderAddonCards()
        {
            if (AddonCards is null) return;
            var cards = new List<AddonCardView>
        {
            new("Cinemeta", "Built-in", "Movies & Series",
                "Movie and series catalogue available in Open Stream.", StremioAddonClient.CinemetaManifest.AbsoluteUri, false,
                GetAddonLogoUri(StremioAddonClient.CinemetaManifest))
        };
            foreach (var addon in PrototypeSettings.GetStreamAddons())
            {
                if (string.Equals(addon.ManifestUri.AbsoluteUri, StremioAddonClient.CinemetaManifest.AbsoluteUri,
                        StringComparison.OrdinalIgnoreCase)) continue;

                var manifestUrl = addon.ManifestUri.AbsoluteUri;
                _addonMetadata.TryGetValue(manifestUrl, out var manifest);
                var unavailable = _addonMetadataFailures.Contains(manifestUrl);
                var displayName = GetAddonDisplayName(manifest, addon.ManifestUri);
                var category = GetAddonCategory(manifest);
                var status = unavailable ? "Unavailable" : manifest is null ? "Checking…" : "Installed";
                var statusBackground = unavailable ? "#45232B" : manifest is null ? "#3A321D" : "#173A2D";
                var statusForeground = unavailable ? "#FFC0C8" : manifest is null ? "#FFE29A" : "#9BE7BD";

                var description = unavailable
                    ? "The provider manifest could not be reached. Check the connection or import an updated manifest."
                    : GetAddonDescription(manifest?.Description, addon.ManifestUri, category);
                cards.Add(new AddonCardView(displayName,
                    string.IsNullOrWhiteSpace(manifest?.Version) ? "" : "v" + manifest.Version,
                    category, description,
                    manifestUrl, _canManageAccountAddons, GetAddonLogoUri(addon.ManifestUri), status,
                    statusBackground, statusForeground));
            }

            var installedCount = cards.Count(card => card.StatusText == "Installed" || card.StatusText == "Built-in");
            var unavailableCount = cards.Count(card => card.StatusText == "Unavailable");
            AddonSummaryText.Text = cards.Count == 1
                ? "Your built-in catalogue is ready. Import a manifest or sync your account to add stream or subtitle providers."
                : $"{installedCount} ready  ·  {unavailableCount} unavailable  ·  {cards.Count - 1 - installedCount - unavailableCount} checking. Select a provider for details or actions.";
            ReplaceItems(AddonCards, cards);
            AddonEmptyDetail.Visibility = Visibility.Collapsed;
            UpdateAddonGridLayout(AddonCards.ActualWidth);
        }

        /// <summary>
        /// Get addon display name.
        /// </summary>
        private static string GetAddonDisplayName(AddonManifest? manifest, Uri manifestUri)
        {
            if (!string.IsNullOrWhiteSpace(manifest?.Name)) return manifest.Name.Trim();
            if (!string.IsNullOrWhiteSpace(manifest?.Id))
            {
                var id = manifest.Id.Trim();
                var separator = id.LastIndexOf('.');
                var candidate = separator >= 0 ? id[(separator + 1)..] : id;
                if (!string.IsNullOrWhiteSpace(candidate)) return ToDisplayWords(candidate);
            }

            var host = manifestUri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
                ? manifestUri.Host[4..] : manifestUri.Host;
            var labels = host.Split('.', StringSplitOptions.RemoveEmptyEntries);
            var name = labels.Length > 1 ? labels[^2] : labels[0];
            return ToDisplayWords(name);
        }

        /// <summary>
        /// To display words.
        /// </summary>
        private static string ToDisplayWords(string value)
        {
            var words = value.Replace('-', ' ').Replace('_', ' ').Trim();
            return System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(words);
        }

        /// <summary>
        /// Get addon category.
        /// </summary>
        private static string GetAddonCategory(AddonManifest? manifest)
        {
            if (manifest is null) return "Stremio add-on";
            if (manifest.Resources.Any(resource =>
                resource.ValueKind == System.Text.Json.JsonValueKind.String && resource.GetString() == "subtitles" ||
                resource.ValueKind == System.Text.Json.JsonValueKind.Object &&
                resource.TryGetProperty("name", out var name) && name.GetString() == "subtitles"))
                return "Subtitle provider";
            var types = manifest.Types.Where(type => !string.IsNullOrWhiteSpace(type))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (types.Count > 0) return string.Join(" · ", types.Select(ToDisplayWords));
            if (manifest.Resources.Any(resource => resource.ValueKind == System.Text.Json.JsonValueKind.String &&
                    string.Equals(resource.GetString(), "stream", StringComparison.OrdinalIgnoreCase)))
                return "Stream provider";
            if (manifest.Catalogs.Count > 0) return "Catalogue provider";
            return "Stremio add-on";
        }

        /// <summary>
        /// Get addon description.
        /// </summary>
        private static string GetAddonDescription(string? description, Uri manifestUri, string category)
        {
            if (!string.IsNullOrWhiteSpace(description) &&
                (description.Contains("OBSOLETE CONFIGURATION", StringComparison.OrdinalIgnoreCase) ||
                 description.Contains("PLEASE RE-CONFIGURE", StringComparison.OrdinalIgnoreCase)))
            {
                return "Configuration needs updating. Generate a fresh manifest from the provider, then import it again. Your saved entry has been kept.";
            }

            if (!string.IsNullOrWhiteSpace(description)) return description.Trim();
            return category switch
            {
                "Stream provider" => $"Provides stream sources through {manifestUri.Host}.",
                "Catalogue provider" => $"Provides browseable movie or series catalogues through {manifestUri.Host}.",
                _ => $"Connected Stremio provider at {manifestUri.Host}."
            };
        }

        /// <summary>
        /// Get addon logo uri.
        /// </summary>
        private Uri? GetAddonLogoUri(Uri manifestUri)
        {
            if (!_addonMetadata.TryGetValue(manifestUri.AbsoluteUri, out var manifest) ||
                string.IsNullOrWhiteSpace(manifest.Logo)) return null;
            if (!Uri.TryCreate(manifestUri, manifest.Logo, out var logoUri) || logoUri.Scheme != Uri.UriSchemeHttps)
                return null;
            return logoUri;
        }

        /// <summary>
        /// Load addon metadata asynchronously.
        /// </summary>
        private async Task LoadAddonMetadataAsync()
        {
            _addonMetadataRequest?.Cancel();
            var request = new CancellationTokenSource();
            _addonMetadataRequest = request;
            var addons = new[] { new AddonEndpoint("Cinemeta", StremioAddonClient.CinemetaManifest) }
                .Concat(PrototypeSettings.GetStreamAddons()).ToList();
            foreach (var addon in addons)
            {
                if (request.IsCancellationRequested || AddonsPanel.Visibility != Visibility.Visible) break;
                if (_addonMetadata.ContainsKey(addon.ManifestUri.AbsoluteUri)) continue;
                try
                {
                    var manifest = await _client.GetManifestAsync(addon.ManifestUri, request.Token);
                    if (request.IsCancellationRequested) break;
                    _addonMetadata[addon.ManifestUri.AbsoluteUri] = manifest;
                    _addonMetadataFailures.Remove(addon.ManifestUri.AbsoluteUri);
                    RenderAddonCards();
                }
                catch (OperationCanceledException) { break; }
                catch (Exception exception)
                {
                    _addonMetadataFailures.Add(addon.ManifestUri.AbsoluteUri);
                    DiagnosticsService.Current.Warn("addons", $"Metadata unavailable for {addon.ManifestUri.Host}: {exception.Message}");
                    RenderAddonCards();
                }
            }
            if (ReferenceEquals(_addonMetadataRequest, request)) _addonMetadataRequest = null;
            request.Dispose();
        }

        /// <summary>
        /// Toggle add provider form.
        /// </summary>
        private void ToggleAddProviderForm(object sender, RoutedEventArgs e)
        {
            if (!_canManageAccountAddons) return;
            AddProviderForm.Visibility = AddProviderForm.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            if (AddProviderForm.Visibility == Visibility.Visible) AddonUrlsBox.Focus(FocusState.Programmatic);
            else AddProviderButton.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Sync addons from page.
        /// </summary>
        private void SyncAddonsFromPage(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            if (_accountClient.TryGetSession() is null)
            {
                ShowAccount(sender, e);
                return;
            }
            AddonSummaryText.Text = "Syncing add-ons from your Stremio account...";
            SyncAccountAddons(sender, e);
        }

        /// <summary>
        /// Addon grid host loaded.
        /// </summary>
        private void AddonGridHostLoaded(object sender, RoutedEventArgs e) =>
            UpdateAddonGridLayout(AddonCards.ActualWidth);

        /// <summary>
        /// Update addon grid layout.
        /// </summary>
        private void UpdateAddonGridLayout(double width)
        {
            if (width <= 0) return;

            // Keep the provider list strictly vertical so D-pad up/down always
            // moves between predictable rows, regardless of TV viewport width.
            var layout = TvLayout.GetAddonGridLayout(width);
            AddonImportActions.Orientation = layout.StackImportActions ? Orientation.Vertical : Orientation.Horizontal;
            SaveProvidersButton.XYFocusDown = layout.StackImportActions ? SyncProvidersButton : AddonCards;
            SyncProvidersButton.XYFocusUp = layout.StackImportActions ? SaveProvidersButton : AddonUrlsBox;
            AddonSyncAccountButton.XYFocusDown = AddonCards;
            AddonCards.XYFocusUp = AddonSyncAccountButton;
        }

        /// <summary>
        /// Addon cards pointer moved.
        /// </summary>
        private void AddonCardsPointerMoved(object sender, PointerRoutedEventArgs e)
        {
            DependencyObject? current = e.OriginalSource as DependencyObject;
            while (current is not null && current is not ListViewItem)
                current = VisualTreeHelper.GetParent(current);

            if (current is ListViewItem item && item.IsEnabled && item.Visibility == Visibility.Visible)
                item.Focus(FocusState.Pointer);
        }

        /// <summary>
        /// Focus addon list.
        /// </summary>
        private void FocusAddonList(object sender, RoutedEventArgs e)
        {
            AddonCards.Focus(FocusState.Programmatic);
            if (AddonCards.Items.Count > 0 && AddonCards.ContainerFromIndex(0) is ListViewItem firstItem)
                firstItem.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Remove addon card.
        /// </summary>
        private async void RemoveAddonCard(object sender, RoutedEventArgs e)
        {
            if (_isSyncing || !_canManageAccountAddons || sender is not Button button || button.Tag is not AddonCardView addon ||
                addon.RemoveVisibility != Visibility.Visible) return;

            var accountId = PrototypeSettings.ActiveAccountId;
            var confirmation = new ContentDialog
            {
                Title = $"Remove {addon.Name}?",
                Content = "This removes the provider from this Xbox. You can import it again later.",
                PrimaryButtonText = "Remove",
                CloseButtonText = "Cancel"
            };
            if (await confirmation.ShowAsync() != ContentDialogResult.Primary || _isSyncing || accountId != PrototypeSettings.ActiveAccountId) return;

            PrototypeSettings.MarkAddonRemoved(addon.ManifestUrl);
            PrototypeSettings.SetStreamAddons(PrototypeSettings.GetStreamAddons()
                .Where(item => !string.Equals(item.ManifestUri.AbsoluteUri, addon.ManifestUrl, StringComparison.OrdinalIgnoreCase)));
            _addonMetadata.Remove(addon.ManifestUrl);
            UpdateAddonSummary();
            AddonSummaryText.Text = $"Removed {addon.Name}.";
            InvalidateCatalogues();
            AddonCards.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Addon tile clicked.
        /// </summary>
        private async void AddonTileClicked(object sender, ItemClickEventArgs e)
        {
            if (_isSyncing || e.ClickedItem is not AddonCardView addon) return;
            var accountId = PrototypeSettings.ActiveAccountId;
            var details = new ContentDialog
            {
                Title = addon.Name,
                Content = $"{addon.Category}{(addon.Version.Length > 0 ? " | " + addon.Version : "")}\n\n{addon.Description}\n\n{addon.ManifestUrl}",
                PrimaryButtonText = addon.RemoveVisibility == Visibility.Visible ? "Remove" : "Copy manifest URL",
                SecondaryButtonText = addon.RemoveVisibility == Visibility.Visible ? "Copy manifest URL" : "",
                CloseButtonText = "Back"
            };
            var result = await details.ShowAsync();
            if (result == ContentDialogResult.Secondary || result == ContentDialogResult.Primary && addon.RemoveVisibility != Visibility.Visible)
            {
                CopyAddonUrl(addon.ManifestUrl);
            }
            else if (result == ContentDialogResult.Primary)
            {
                var confirmation = new ContentDialog
                {
                    Title = $"Remove {addon.Name}?",
                    Content = "This removes the provider from this Xbox. You can import it again later.",
                    PrimaryButtonText = "Remove",
                    CloseButtonText = "Cancel"
                };
                if (await confirmation.ShowAsync() != ContentDialogResult.Primary || _isSyncing || accountId != PrototypeSettings.ActiveAccountId) return;
                PrototypeSettings.MarkAddonRemoved(addon.ManifestUrl);
                PrototypeSettings.SetStreamAddons(PrototypeSettings.GetStreamAddons()
                    .Where(item => !string.Equals(item.ManifestUri.AbsoluteUri, addon.ManifestUrl, StringComparison.OrdinalIgnoreCase)));
                _addonMetadata.Remove(addon.ManifestUrl);
                UpdateAddonSummary();
                AddonSummaryText.Text = $"Removed {addon.Name}.";
                InvalidateCatalogues();
            }
        }

        /// <summary>
        /// Copy addon url.
        /// </summary>
        private void CopyAddonUrl(string url)
        {
            var package = new DataPackage();
            package.SetText(url);
            Clipboard.SetContent(package);
            AddonSummaryText.Text = "Manifest URL copied to clipboard.";
        }

        /// <summary>
        /// Show account.
        /// </summary>
        private void ShowAccount(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Profile");
            ShowPanel(AccountPanel, _isSignedIn ? "Profile" : "Login",
                _isSignedIn ? "Manage your signed-in Stremio account" : "Sign in and synchronize your configured add-ons");
        }

        /// <summary>
        /// Update account navigation.
        /// </summary>
        private void UpdateAccountNavigation(bool isSignedIn, string? email = null, string? id = null, int addonCount = 0, string? avatar = null)
        {
            _isSignedIn = isSignedIn;
            AccountNavLabel.Text = isSignedIn ? "Profile" : "Login";
            ProfileInitialBadge.Visibility = isSignedIn ? Visibility.Visible : Visibility.Collapsed;
            ProfileInitialText.Text = isSignedIn ? ProfileAvatarInitialText.Text : "";
            HeroInitials.Text = ProfileInitialText.Text;
            GuestIcon.Visibility = isSignedIn ? Visibility.Collapsed : Visibility.Visible;
            SignedOutAccountContent.Visibility = isSignedIn ? Visibility.Collapsed : Visibility.Visible;
            SignedInProfileContent.Visibility = isSignedIn ? Visibility.Visible : Visibility.Collapsed;
            ProfileEmailText.Text = isSignedIn && !string.IsNullOrWhiteSpace(email) ? email : "";
            ProfileIdText.Text = isSignedIn && !string.IsNullOrWhiteSpace(id) ? id : "Available after verification";
            ProfileAddonCountText.Text = isSignedIn ? addonCount.ToString(System.Globalization.CultureInfo.CurrentCulture) : "";
            AccountStatusBanner.MaxWidth = isSignedIn ? double.PositiveInfinity : 580;
            if (isSignedIn && !string.IsNullOrWhiteSpace(email))
                PrototypeSettings.SaveProfileCache(new AccountProfileCache(email, id ?? "", avatar, addonCount));
        }

        /// <summary>Arrange account cards against real available width, keeping narrow layouts vertically navigable.</summary>
        private void ProfileManagementSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.NewSize.Width <= 0) return;
            var wide = e.NewSize.Width >= 760;
            ProfileActionsColumn.Width = wide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            ProfileManagementGrid.ColumnSpacing = wide ? 16 : 0;
            ProfileManagementGrid.RowSpacing = wide ? 0 : 16;
            Grid.SetColumn(ProfileActionsPanel, wide ? 1 : 0);
            Grid.SetRow(ProfileActionsPanel, wide ? 0 : 1);
        }

        /// <summary>Keep avatar initials consistent between the account header and profile selector.</summary>
        private static string GetProfileInitials(string name) =>
            string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Take(2).Select(word => System.Globalization.StringInfo.GetNextTextElement(word))).ToUpperInvariant();

        private void UpdateProfileDisplayName(string name)
        {
            ProfileNameText.Text = name;
            SettingsProfileName.Text = string.IsNullOrWhiteSpace(name) ? "Profile" : name;
            var initials = Experience.Get("Avatar") switch {
                "Star" => "\u2605", "Diamond" => "\u25C6", "Circle" => "\u25CF", _ => GetProfileInitials(name) };
            ProfileAvatarInitialText.Text = initials;
            ProfileInitialText.Text = initials;
            HeroInitials.Text = _isSignedIn ? initials : "";
        }

        /// <summary>
        /// Set account status.
        /// </summary>
        private void SetAccountStatus(string message, AccountStatus status)
        {
            AccountStatusText.Text = message;
            var (background, foreground) = status switch
            {
                AccountStatus.Success => ("#1A3B2A", "#A7F3C5"),
                AccountStatus.Error => ("#4A1D28", "#FFC1C7"),
                _ => ("#202431", "#A6A8B6")
            };
            AccountStatusBanner.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255,
                Convert.ToByte(background.Substring(1, 2), 16), Convert.ToByte(background.Substring(3, 2), 16), Convert.ToByte(background.Substring(5, 2), 16)));
            AccountStatusText.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255,
                Convert.ToByte(foreground.Substring(1, 2), 16), Convert.ToByte(foreground.Substring(3, 2), 16), Convert.ToByte(foreground.Substring(5, 2), 16)));
        }

        private enum AccountStatus { Neutral, Success, Error }

        /// <summary>
        /// Show diagnostics.
        /// </summary>
        private void ShowDiagnostics(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Settings");
            ShowPanel(DiagnosticsPanel, "Diagnostics", "Bounded in-memory event log");
            Shell?.FocusLeftRail();
            UpdateMemory();
            _memoryTimer.Start();
        }

        /// <summary>
        /// Show panel.
        /// </summary>
        private void ShowPanel(UIElement panel, string title, string subtitle)
        {
            var focusedElement = FocusManager.GetFocusedElement() as DependencyObject;
            var focusWasInContent = false;
            for (var ancestor = focusedElement; ancestor is not null; ancestor = VisualTreeHelper.GetParent(ancestor))
            {
                if (ReferenceEquals(ancestor, ContentSurface)) { focusWasInContent = true; break; }
            }
            // Requests, animations, speech, and diagnostic polling belong to the
            // visible panel. Stop them before transferring focus to another panel.
            _request?.Cancel();
            _memoryTimer.Stop();
            BusyIndicator.IsActive = false;
            _posterRequest?.Cancel();
            if (!ReferenceEquals(panel, AddonsPanel)) _addonMetadataRequest?.Cancel();
            if (!ReferenceEquals(panel, HomePanel))
            {
                _pulse?.Stop();
                _homeCatalogRequest?.Cancel();
            }
            _focusedCard?.SetFocused(false);
            _focusedCard = null;
            if (!ReferenceEquals(panel, DiscoverPanel))
            {
                _discoverVersion++;
                _browseRequest?.Cancel();
                _voiceRequest?.Cancel();
                SearchKeyboardPanel.Visibility = Visibility.Collapsed;
                SetDiscoverResultsVisible(_discoverHasResults);
                HideInputPane();
            }
            foreach (var candidate in new UIElement[]
                     { HomePanel, DiscoverPanel, LibraryPanel, PlaybackLabPanel, AddonsPanel, ServerPanel, AccountPanel, SettingsPanel, DiagnosticsPanel })
            {
                candidate.Visibility = ReferenceEquals(candidate, panel) ? Visibility.Visible : Visibility.Collapsed;
            }
            UpdateControllerStrip();
            PageTitle.Text = Caption(title);
            PageSubtitle.Text = Caption(subtitle);
            MainHeader.Visibility = ReferenceEquals(panel, HomePanel) ? Visibility.Collapsed : Visibility.Visible;
            HeaderText.Visibility = ReferenceEquals(panel, HomePanel) ? Visibility.Collapsed : Visibility.Visible;
            HeaderActions.Visibility = Visibility.Collapsed;
            HeaderSearchButton.Visibility = ReferenceEquals(panel, DiscoverPanel) ? Visibility.Collapsed : Visibility.Visible;
            HomeRefreshButton.Visibility = ReferenceEquals(panel, HomePanel) ? Visibility.Visible : Visibility.Collapsed;

            // Explicitly bridge the top navigation and the active content region.
            // This makes D-pad Up/Down predictable even when responsive layouts move
            // controls into a different row or column.
            var firstControl = FocusManager.FindFirstFocusableElement(panel) as Control;
            if (focusWasInContent && App.IsXbox && FocusHomeContent()) return;
            if (focusWasInContent && firstControl is not null)
                firstControl.Focus(FocusState.Programmatic);
        }

        // Xbox may not expose a desktop input pane; navigation must continue either way.
        private static void HideInputPane()
        {
            try { InputPane.GetForCurrentView()?.TryHide(); }
            catch (Exception) { }
        }


        /// <summary>
        /// Begin request.
        /// </summary>
        private void BeginRequest(string status)
        {
            // One foreground catalog/account operation owns the shared progress UI.
            // Cancelling here also prevents stale results appearing after navigation.
            _request?.Cancel();
            _request = new CancellationTokenSource();
            BusyIndicator.IsActive = true;
            NetworkStatusText.Text = status;
        }

        /// <summary>
        /// End request.
        /// </summary>
        private void EndRequest() => BusyIndicator.IsActive = false;

        /// <summary>
        /// Update memory.
        /// </summary>
        private void UpdateMemory()
        {
            var used = MemoryManager.AppMemoryUsage / 1024d / 1024d;
            var limit = MemoryManager.AppMemoryUsageLimit / 1024d / 1024d;
            ReplaceItems(DiagnosticsList, Diagnostics.Select(entry => entry.Display));
            MemoryText.Text = $"Memory  {used:N1} MB / {limit:N1} MB  ({used / limit:P1})";
        }

        /// <summary>
        /// Try go back.
        /// </summary>
        internal bool TryGoBack()
        {
            if (SearchKeyboardPanel.Visibility == Visibility.Visible)
            {
                SearchKeyboardPanel.Visibility = Visibility.Collapsed;
                SetDiscoverResultsVisible(_discoverHasResults);
                KeyboardButton.Focus(FocusState.Programmatic);
                return true;
            }
            if (ServerPanel.Visibility == Visibility.Visible || PlaybackLabPanel.Visibility == Visibility.Visible ||
                DiagnosticsPanel.Visibility == Visibility.Visible)
            {
                var returnTarget = ServerPanel.Visibility == Visibility.Visible ? ServerButton :
                    PlaybackLabPanel.Visibility == Visibility.Visible ? PlaybackLabButton : DiagnosticsButton;
                ShowSettings(this, new RoutedEventArgs());
                returnTarget.Focus(FocusState.Programmatic);
            }
            else if (HomePanel.Visibility != Visibility.Visible)
            {
                ShowHome(this, new RoutedEventArgs());
                Shell?.FocusContent();
            }
            else return false;
            return true;
        }

        /// <summary>
        /// Show error asynchronously.
        /// </summary>
        private static async Task ShowErrorAsync(string title, string message)
        {
            try
            {
                await new ContentDialog
                {
                    Title = title,
                    Content = message,
                    CloseButtonText = "Back"
                }.ShowAsync();
            }
            catch (OperationCanceledException)
            {
                // The dialog was dismissed by navigation, suspension, or shutdown.
            }
        }
    }

    public sealed class AddonCardView
    {
        /// <summary>
        /// Create the display model for an installed provider card.
        /// </summary>
        public AddonCardView(string name, string version, string category, string description, string manifestUrl,
            bool removable, Uri? logoUri, string? statusText = null,
            string? statusBackground = null, string? statusForeground = null)
        {
            Name = string.IsNullOrWhiteSpace(name) ? "Unknown provider" : name;
            Version = version;
            Category = category;
            CategoryLine = string.IsNullOrWhiteSpace(version) ? category : $"{category}  ·  {version}";
            Description = string.IsNullOrWhiteSpace(description) ? "Provider details have not been supplied." : description;
            ManifestUrl = manifestUrl;
            RemoveVisibility = removable ? Visibility.Visible : Visibility.Collapsed;
            ShareVisibility = Visibility.Visible;
            StatusText = statusText ?? (removable ? "Installed" : "Built-in");
            StatusBackground = statusBackground ?? (removable ? "#173A2D" : "#12354A");
            StatusForeground = statusForeground ?? (removable ? "#9BE7BD" : "#8EDBFF");
            LogoSource = logoUri is null ? null : new BitmapImage(logoUri);
        }

        public string Name { get; }
        public string Version { get; }
        public string Category { get; }
        public string CategoryLine { get; }
        public string Description { get; }
        public string StatusText { get; }
        public string StatusBackground { get; }
        public string StatusForeground { get; }
        public string ManifestUrl { get; }
        public Visibility RemoveVisibility { get; }
        public Visibility ShareVisibility { get; }
        public BitmapImage? LogoSource { get; }
    }
}

