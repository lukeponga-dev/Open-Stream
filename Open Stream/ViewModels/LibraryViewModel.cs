// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Collections.ObjectModel;
using System.Windows.Input;
using Open_Stream.Models;
using Windows.UI.Xaml;

namespace Open_Stream.ViewModels;

/// <summary>
/// Library and Playback Lab state and logic (MVVM: see docs/architecture.md).
/// The view binds to <see cref="Items"/> and <see cref="DirectUrl"/> and forwards
/// navigation/focus work only; loading and validation live here.
/// </summary>
internal sealed class LibraryViewModel : ViewModelBase
{
    private readonly Func<IReadOnlyList<MetaItem>>? _loadLibrary;

    /// <param name="loadLibrary">Library loader supplied by the composition root
    /// (<see cref="MainViewModel"/>); null in isolated tests that call
    /// <see cref="UpdateItemCount"/> directly.</param>
    public LibraryViewModel(Func<IReadOnlyList<MetaItem>>? loadLibrary = null) => _loadLibrary = loadLibrary;

    /// <summary>Saved titles bound to the library grid.</summary>
    public ObservableCollection<MetaItem> Items { get; } = new();

    // Hide the empty-library message until the collection has been refreshed.
    private Visibility _emptyVisibility = Visibility.Collapsed;
    public Visibility EmptyVisibility { get => _emptyVisibility; private set => SetProperty(ref _emptyVisibility, value); }

    /// <summary>Shows the empty-state notice only after a refresh confirms there are no saved titles.</summary>
    public void UpdateItemCount(int count) => EmptyVisibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// Reloads saved titles from the loader. With <paramref name="preserveUnchangedItems"/>,
    /// an unchanged sequence leaves <see cref="Items"/> untouched so controller focus
    /// and virtualized containers survive returning from Details/Player.
    /// </summary>
    public void Refresh(bool preserveUnchangedItems = false)
    {
        if (_loadLibrary is null) return;
        var items = _loadLibrary();
        var unchanged = preserveUnchangedItems && Items.Count == items.Count &&
            Items.Select(item => (item.Type, item.Id))
                .SequenceEqual(items.Select(item => (item.Type, item.Id)));
        if (!unchanged)
        {
            Items.Clear();
            foreach (var item in items) Items.Add(item);
        }
        // The notice reflects the actual populated collection, including account sync and local edits.
        UpdateItemCount(Items.Count);
    }

    // Public, authorised Big Buck Bunny fixture for direct playback testing.
    private string _directUrl = "https://open-stream-certification.vercel.app/media/BigBuckBunny_320x180.mp4";
    /// <summary>Playback Lab media URL, bound two-way to the text box.</summary>
    public string DirectUrl { get => _directUrl; set => SetProperty(ref _directUrl, value); }

    /// <summary>Set by the view, which owns navigation to the player.</summary>
    public ICommand? PlayDirectUrlCommand { get; set; }

    /// <summary>Validates the Playback Lab URL: absolute HTTP(S) only.</summary>
    public bool TryParseDirectUrl(out Uri? uri)
    {
        if (Uri.TryCreate(DirectUrl.Trim(), UriKind.Absolute, out var parsed) &&
            (parsed.Scheme == Uri.UriSchemeHttp || parsed.Scheme == Uri.UriSchemeHttps))
        {
            uri = parsed;
            return true;
        }
        uri = null;
        return false;
    }
}
