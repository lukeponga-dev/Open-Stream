// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Windows.Input;
namespace Open_Stream.ViewModels;

/// <summary>Tracks playback lifecycle independently of native XAML controls.</summary>
internal sealed class PlayerViewModel : ViewModelBase
{
    // A single title drives both the loading and playback overlays.
    private string _title = "";
    public string Title { get => _title; set => SetProperty(ref _title, value); }
    // Overlay labels and progress are observable so the view does not assign control content.
    private string _status = "Opening media";
    private string _playPauseLabel = "Pause";
    private string _muteLabel = "Mute";
    private double _loadingProgress;
    private bool _loadingIndeterminate = true;
    public string Status { get => _status; set => SetProperty(ref _status, value); }
    public string PlayPauseLabel { get => _playPauseLabel; set => SetProperty(ref _playPauseLabel, value); }
    public string MuteLabel { get => _muteLabel; set => SetProperty(ref _muteLabel, value); }
    // Segoe MDL2 Assets glyphs for the icon-only transport buttons (Pause, Play, Replay, Volume, Mute).
    public const string PauseGlyph = "\uE769", PlayGlyph = "\uE768", ReplayGlyph = "\uE72C", VolumeGlyph = "\uE767", MutedGlyph = "\uE74F";
    private string _playPauseGlyph = PauseGlyph;
    private string _muteGlyph = VolumeGlyph;
    public string PlayPauseGlyph { get => _playPauseGlyph; set => SetProperty(ref _playPauseGlyph, value); }
    public string MuteGlyph { get => _muteGlyph; set => SetProperty(ref _muteGlyph, value); }
    // The loading screen distinguishes real buffer measurements from indeterminate preparation.
    private string _loadingDetail = "";
    private string _loadingElapsed = "Elapsed 0:00";
    private string _loadingProgressLabel = "Waiting for data";
    public string LoadingDetail { get => _loadingDetail; set => SetProperty(ref _loadingDetail, value); }
    public string LoadingElapsed { get => _loadingElapsed; set => SetProperty(ref _loadingElapsed, value); }
    public string LoadingProgressLabel { get => _loadingProgressLabel; set => SetProperty(ref _loadingProgressLabel, value); }
    public double LoadingProgress { get => _loadingProgress; set => SetProperty(ref _loadingProgress, value); }
    public bool LoadingIndeterminate { get => _loadingIndeterminate; set => SetProperty(ref _loadingIndeterminate, value); }
    /// <summary>Displays a measured percentage, or an indeterminate state when no valid measurement is available.</summary>
    public void SetLoadingProgress(double? percent, string label, string waitingLabel)
    {
        if (percent is double value && double.IsFinite(value))
        {
            LoadingProgress = Math.Clamp(value, 0, 100);
            LoadingProgressLabel = $"{label} {LoadingProgress:0}%";
            LoadingIndeterminate = false;
        }
        else
        {
            LoadingProgress = 0;
            LoadingProgressLabel = waitingLabel;
            LoadingIndeterminate = true;
        }
    }

    // The native player supplies timing; the slider reports user seeks through its existing event.
    private double _position, _duration = 100;
    private bool _canSeek;
    private string _currentTime = "0:00", _durationTime = "0:00";
    public double Position { get => _position; set => SetProperty(ref _position, value); }
    public double Duration { get => _duration; set => SetProperty(ref _duration, value); }
    public bool CanSeek { get => _canSeek; set => SetProperty(ref _canSeek, value); }
    public string CurrentTime { get => _currentTime; set => SetProperty(ref _currentTime, value); }
    public string DurationTime { get => _durationTime; set => SetProperty(ref _durationTime, value); }
    // Commands run in managed code via routed UI events; native media operations remain at the platform boundary.
    public ICommand? PlayPauseCommand { get; set; }
    public ICommand? RewindCommand { get; set; }
    public ICommand? ForwardCommand { get; set; }
    public ICommand? MuteCommand { get; set; }
    public ICommand? BackCommand { get; set; }
    // Navigation activity, decoder readiness, buffering and completion represent separate lifecycle states.
    private bool _active, _mediaReady, _buffering, _completed;
    private string _loadingStage = "Opening media";
    private TimeSpan _preparationLimit;
    private DateTimeOffset _loadingStartedAt;

    public bool Active { get => _active; set => SetProperty(ref _active, value); }
    public bool MediaReady { get => _mediaReady; set => SetProperty(ref _mediaReady, value); }
    public bool Buffering { get => _buffering; set => SetProperty(ref _buffering, value); }
    public bool Completed { get => _completed; set => SetProperty(ref _completed, value); }
    public string LoadingStage { get => _loadingStage; set => SetProperty(ref _loadingStage, value); }
    /// <summary>Startup deadline selected for the current playback mode.</summary>
    public TimeSpan PreparationLimit { get => _preparationLimit; set => SetProperty(ref _preparationLimit, value); }
    public DateTimeOffset LoadingStartedAt { get => _loadingStartedAt; set => SetProperty(ref _loadingStartedAt, value); }
}
