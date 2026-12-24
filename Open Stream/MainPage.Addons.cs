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
                "Movie and series catalogue available in OpenStream TV.", StremioAddonClient.CinemetaManifest.AbsoluteUri, false,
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
