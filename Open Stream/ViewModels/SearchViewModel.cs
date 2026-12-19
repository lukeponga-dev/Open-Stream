namespace Open_Stream.ViewModels;

/// <summary>Stores the search query independently of keyboard and voice input.</summary>
internal sealed class SearchViewModel : ViewModelBase
{
    private string _query = "";
    /// <summary>Editable query bound to the search box used by controller and keyboard input.</summary>
    public string Query { get => _query; set => SetProperty(ref _query, value); }
}
