// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Open_Stream.ViewModels;

/// <summary>Provides change notifications for XAML-bound view models.</summary>
internal abstract class ViewModelBase : INotifyPropertyChanged
{
    // Binding notifications run on the calling thread; marshal background updates before setting properties.
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Updates a value and notifies observers only when it changes.</summary>
    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        // CallerMemberName supplies the binding path without duplicate property-name strings.
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
}
