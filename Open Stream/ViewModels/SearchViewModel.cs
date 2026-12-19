// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

namespace Open_Stream.ViewModels;

/// <summary>Stores the search query independently of keyboard and voice input.</summary>
internal sealed class SearchViewModel : ViewModelBase
{
    private string _query = "";
    /// <summary>Editable query bound to the search box used by controller and keyboard input.</summary>
    public string Query { get => _query; set => SetProperty(ref _query, value); }
}
