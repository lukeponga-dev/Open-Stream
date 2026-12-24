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
            if (e.Key != VirtualKey.GamepadY) return;
            e.Handled = true;
            OpenSection("Search");
            SearchBox.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Set discover results visible.
        /// </summary>
        private void SetDiscoverResultsVisible(bool visible)
        {
            _discoverHasResults = visible;
            DiscoverSuggestions.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
            DiscoverGrid.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>
        /// Search asynchronously.
        /// </summary>
        private async Task SearchAsync()
        {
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
            InputPane.GetForCurrentView().TryHide();
            BeginRequest("Searching...");
            var request = _request!;
            DiscoverStatusText.Text = $"Searching for \"{query}\"...";
            DiscoverGrid.Items.Clear();
            try
            {
                // Load both media categories concurrently; the captured request identifies this search.
                var movies = _client.GetCatalogAsync("movie", search: query, cancellationToken: request.Token);
                var series = _client.GetCatalogAsync("series", search: query, cancellationToken: request.Token);
                await Task.WhenAll(movies, series);
                request.Token.ThrowIfCancellationRequested();
                ReplaceItems(DiscoverGrid, movies.Result.Concat(series.Result).ToList());
                NetworkStatusText.Text = $"{DiscoverGrid.Items.Count} search results";
                DiscoverStatusText.Text = DiscoverGrid.Items.Count == 0
                    ? $"No matches for \"{query}\". Try another title or a shorter name."
                    : $"Results for \"{query}\"";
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
                case "Search": ShowDiscover(this, args); break;
                case "Discover": ShowDiscover(this, args); DiscoverMovieCollectionButton.Focus(FocusState.Programmatic); break;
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
            InputPane.GetForCurrentView().TryHide();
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
        /// Show home.
        /// </summary>
        private async void ShowHome(object sender, RoutedEventArgs e)
        {
            RefreshContinueWatching();
            Shell?.SelectSection("Home");
            ShowPanel(HomePanel, "Home", "Pick up where you left off or find your next favourite");
            if (MovieGrid.Items.Count + SeriesGrid.Items.Count == 0) await LoadHomeAsync();
        }

        /// <summary>
        /// Show discover.
        /// </summary>
        private void ShowDiscover(object sender, RoutedEventArgs e)
        {
            Shell?.SelectSection("Discover");
            ShowPanel(DiscoverPanel, "Discover", "Find your next movie or series");
            SearchBox.Text = "";
            DiscoverStatusText.Text = "Search for a title or browse a popular collection.";
            SetDiscoverResultsVisible(false);
            SearchBox.Focus(FocusState.Programmatic);
        }

        /// <summary>
        /// Show movie catalog.
        /// </summary>
        private async void ShowMovieCatalog(object sender, RoutedEventArgs e) => await ShowCatalogAsync("movie");
        /// <summary>
        /// Show series catalog.
        /// </summary>
        private async void ShowSeriesCatalog(object sender, RoutedEventArgs e) => await ShowCatalogAsync("series");

        /// <summary>
        /// Show catalog asynchronously.
        /// </summary>
        private async Task ShowCatalogAsync(string type)
        {
            ShowDiscover(this, new RoutedEventArgs());
            SearchKeyboardPanel.Visibility = Visibility.Collapsed;
            SetDiscoverResultsVisible(true);
            SearchBox.Text = "";
            var label = type == "movie" ? "Popular movies" : "Popular series";
            BeginRequest("Loading " + label.ToLowerInvariant());
            var request = _request!;
            DiscoverGrid.Items.Clear();
            DiscoverStatusText.Text = "Loading " + label.ToLowerInvariant() + "...";
            try
            {
                var items = await _client.GetCatalogAsync(type, cancellationToken: request.Token);
                request.Token.ThrowIfCancellationRequested();
                ReplaceItems(DiscoverGrid, items);
                DiscoverStatusText.Text = items.Count == 0 ? "No titles yet. Try again in a moment." : label;
                if (items.Count > 0) DiscoverGrid.Focus(FocusState.Programmatic);
            }
            catch (OperationCanceledException) { }
            catch (Exception exception)
            {
                DiagnosticsService.Current.Error("catalog", exception.Message);
                DiscoverStatusText.Text = "We couldn't load these titles. Check your internet connection and try again.";
            }
            finally { if (ReferenceEquals(_request, request)) EndRequest(); }
        }

        /// <summary>
        /// Discover category click.
        /// </summary>
        private async void DiscoverCategoryClick(object sender, RoutedEventArgs e)
        {
            if (sender is not Button button || button.Tag is not string category)
                return;

            switch (category)
            {
                case "all":
                    ShowDiscover(this, new RoutedEventArgs());
                    return;
                case "movie":
                    await ShowCatalogAsync("movie");
                    return;
                case "series":
                    await ShowCatalogAsync("series");
                    return;
                default:
                    SearchBox.Text = category;
                    Search(this, new RoutedEventArgs());
                    return;
            }
        }
    }
}
