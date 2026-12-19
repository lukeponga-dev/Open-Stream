using Windows.UI.Xaml;

namespace Open_Stream.ViewModels;

/// <summary>Exposes the library empty state for the existing UWP view.</summary>
internal sealed class LibraryViewModel : ViewModelBase
{
    private Visibility _emptyVisibility = Visibility.Collapsed;
    public Visibility EmptyVisibility { get => _emptyVisibility; set => SetProperty(ref _emptyVisibility, value); }
}
