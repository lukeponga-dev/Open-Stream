// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using Windows.UI.Xaml;

namespace Open_Stream.ViewModels;

/// <summary>Exposes the library empty state for the existing UWP view.</summary>
internal sealed class LibraryViewModel : ViewModelBase
{
    // Hide the empty-library message until the collection has been refreshed.
    private Visibility _emptyVisibility = Visibility.Collapsed;
    public Visibility EmptyVisibility { get => _emptyVisibility; private set => SetProperty(ref _emptyVisibility, value); }

    /// <summary>Shows the empty-state notice only after a refresh confirms there are no saved titles.</summary>
    public void UpdateItemCount(int count) => EmptyVisibility = count == 0 ? Visibility.Visible : Visibility.Collapsed;
}
