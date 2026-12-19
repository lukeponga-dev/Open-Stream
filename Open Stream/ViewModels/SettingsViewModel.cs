// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

namespace Open_Stream.ViewModels;

/// <summary>Provides observable playback server presentation.</summary>
internal sealed class SettingsViewModel : ViewModelBase
{
    private string _serverHost = "None";
    /// <summary>Display-only hostname; the full connection URI remains in persisted settings.</summary>
    public string ServerHost { get => _serverHost; set => SetProperty(ref _serverHost, value); }
}
