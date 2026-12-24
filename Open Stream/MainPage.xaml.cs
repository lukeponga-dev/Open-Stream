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
        private readonly DispatcherTimer _featuredTimer = new() { Interval = TimeSpan.FromSeconds(8) };
        private readonly List<MetaItem> _featuredItems = new();
        private int _featuredIndex;
        private bool _featuredActive;

        private readonly BoundedCache<string, MetaItem> _metadataCache = new(100, TimeSpan.FromMinutes(30));
        private bool _startupCompleted;
        private Button? _firstKeyboardKey;
        private readonly DispatcherTimer _memoryTimer = new() { Interval = TimeSpan.FromSeconds(2) };
        private Control? _lastFocusedItem;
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
                _viewModel.Library.PlayDirectUrlCommand = new Open_Stream.Commands.RelayCommand(PlayDirectUrl);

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
                LocalFilesAddonToggle.IsOn = PrototypeSettings.GetLocalFilesAddonEnabled();
                SelectComboItem(RemoteHttpsCombo, PrototypeSettings.GetRemoteHttpsMode());
                SelectComboItem(TorrentProfileCombo, PrototypeSettings.GetTorrentProfile());
                PosterAnimationsToggle.IsOn = PrototypeSettings.GetPosterAnimationsEnabled();

                BuildSearchKeyboard();
                for (int i = 0; i < 8; i++)
                {
                    MovieSkeletons.Items.Add(i.ToString());
                    SeriesSkeletons.Items.Add(i.ToString());
                }
                _memoryTimer.Tick += (_, _) => UpdateMemory();
                NavigationCacheMode = NavigationCacheMode.Required;
                Loaded += PageLoaded;
                _featuredTimer.Tick += RotateFeatured;
                Unloaded += (_, _) => { _featuredActive = false; _featuredTimer.Stop(); };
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
            RefreshContinueWatching();
            // Details can add or remove saved titles while this page is cached.
            // Keep unchanged item containers intact so controller focus can be restored.
            if (LibraryPanel.Visibility == Visibility.Visible)
                RefreshLibrary(preserveUnchangedItems: true);
            // Returning from Details/Player should restore the last content position.
            // If that virtualized control has been recycled, fall back to the Home tab
            // instead of leaving gamepad focus on a detached element.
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
            _serverRequest?.Cancel();
            _posterRequest?.Cancel();
            _voiceRequest?.Cancel();
            _featuredActive = false; _featuredTimer.Stop();
            base.OnNavigatedFrom(e);
        }

        /// <summary>
        /// Page loaded.
        /// </summary>
        private async void PageLoaded(object sender, RoutedEventArgs e)
        {
            if (_startupCompleted) return;
            _startupCompleted = true;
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
            _focusedCard?.SetFocused(false);
            _focusedCard = null;
            if (!ReferenceEquals(panel, DiscoverPanel))
            {
                _voiceRequest?.Cancel();
                SearchKeyboardPanel.Visibility = Visibility.Collapsed;
                SetDiscoverResultsVisible(_discoverHasResults);
                InputPane.GetForCurrentView().TryHide();
            }
            foreach (var candidate in new UIElement[]
                     { HomePanel, DiscoverPanel, LibraryPanel, PlaybackLabPanel, AddonsPanel, ServerPanel, AccountPanel, SettingsPanel, DiagnosticsPanel })
            {
                candidate.Visibility = ReferenceEquals(candidate, panel) ? Visibility.Visible : Visibility.Collapsed;
            }
            PageTitle.Text = title;
            PageSubtitle.Text = subtitle;
            MainHeader.Visibility = Visibility.Visible;
            HeaderText.Visibility = ReferenceEquals(panel, HomePanel) ? Visibility.Collapsed : Visibility.Visible;
            HeaderActions.Visibility = Visibility.Collapsed;
            HeaderSearchButton.Visibility = ReferenceEquals(panel, DiscoverPanel) ? Visibility.Collapsed : Visibility.Visible;
            HomeRefreshButton.Visibility = ReferenceEquals(panel, HomePanel) ? Visibility.Visible : Visibility.Collapsed;

            // Explicitly bridge the top navigation and the active content region.
            // This makes D-pad Up/Down predictable even when responsive layouts move
            // controls into a different row or column.
            var firstControl = FocusManager.FindFirstFocusableElement(panel) as Control;
            if (focusWasInContent && firstControl is not null)
                firstControl.Focus(FocusState.Programmatic);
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
}
