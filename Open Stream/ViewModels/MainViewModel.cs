// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using Open_Stream.Services;

namespace Open_Stream.ViewModels;

/// <summary>Groups section-specific state for the cached main page.</summary>
internal sealed class MainViewModel
{
    // Stable child instances preserve section state across cached-page navigation.
    public HomeViewModel Home { get; } = new();
    public SearchViewModel Search { get; } = new();
    public LibraryViewModel Library { get; } = new(PrototypeSettings.GetLibrary);
    public SettingsViewModel Settings { get; } = new();
}
