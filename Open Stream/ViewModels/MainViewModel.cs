namespace Open_Stream.ViewModels;

/// <summary>Groups section-specific state for the cached main page.</summary>
internal sealed class MainViewModel
{
    public HomeViewModel Home { get; } = new();
    public SearchViewModel Search { get; } = new();
    public LibraryViewModel Library { get; } = new();
    public SettingsViewModel Settings { get; } = new();
}
