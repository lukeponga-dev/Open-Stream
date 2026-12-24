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
            PrototypeSettings.ActiveAccountId = user.Id;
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

        /// <summary>
        /// Refresh account collections.
        /// </summary>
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
                    Foreground = (Brush)Application.Current.Resources["MutedTextBrush"],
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
                    Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 15, 24, 38)),
                    BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 53, 72, 92)),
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
                            Foreground = (Brush)Application.Current.Resources["MutedTextBrush"],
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
                        Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 213, 244, 255))
                    };
                    choiceRow.Children.Add(new Border
                    {
                        Width = 60, Height = 60, CornerRadius = new CornerRadius(30),
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 36, 75, 99)),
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
            PrototypeSettings.ActiveAccountId = null;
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
            if (MovieGrid.Items.Count + SeriesGrid.Items.Count == 0) await LoadHomeAsync();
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
            var initials = GetProfileInitials(name);
            ProfileAvatarInitialText.Text = initials;
            ProfileInitialText.Text = initials;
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

    }
}
