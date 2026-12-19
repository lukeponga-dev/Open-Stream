namespace Open_Stream.ViewModels;

/// <summary>Provides observable playback server presentation.</summary>
internal sealed class SettingsViewModel : ViewModelBase
{
    private string _serverHost = "None";
    public string ServerHost { get => _serverHost; set => SetProperty(ref _serverHost, value); }
}
