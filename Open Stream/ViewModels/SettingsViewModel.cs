namespace Open_Stream.ViewModels;

/// <summary>Provides observable playback server presentation.</summary>
internal sealed class SettingsViewModel : ViewModelBase
{
    private string _serverHost = "None";
    /// <summary>Display-only hostname; the full connection URI remains in persisted settings.</summary>
    public string ServerHost { get => _serverHost; set => SetProperty(ref _serverHost, value); }
}
