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
        /// Show settings.
        /// </summary>
        private void ShowSettings(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Settings");
            ShowPanel(SettingsPanel, "Settings", "Make the TV experience comfortable for you");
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
        /// Local files addon changed.
        /// </summary>
        private void LocalFilesAddonChanged(object sender, RoutedEventArgs e) =>
            PrototypeSettings.SetLocalFilesAddonEnabled(((ToggleSwitch)sender).IsOn);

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

    }
}
