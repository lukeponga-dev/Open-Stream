// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

namespace Open_Stream.ViewModels;

/// <summary>Observable featured catalog presentation.</summary>
internal sealed class HomeViewModel : ViewModelBase
{
    // Initial hero text remains available until asynchronous catalog loading finishes.
    private string _title = "Discover something great to watch today";
    private string _metadata = "Discover movies and series from your configured add-ons.";
    private string _description = "Your next favourite is waiting.";
    public string Title { get => _title; set => SetProperty(ref _title, value); }
    public string Metadata { get => _metadata; set => SetProperty(ref _metadata, value); }
    public string Description { get => _description; set => SetProperty(ref _description, value); }
}
