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
        /// Refresh the saved titles and their empty-state visibility from a single snapshot.
        /// </summary>
        private void RefreshLibrary(bool preserveUnchangedItems = false)
        {
            var items = PrototypeSettings.GetLibrary();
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

    }
}
