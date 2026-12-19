using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Open_Stream.ViewModels;

/// <summary>Provides change notifications for XAML-bound view models.</summary>
internal abstract class ViewModelBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Updates a value and notifies observers only when it changes.</summary>
    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        return true;
    }
}
