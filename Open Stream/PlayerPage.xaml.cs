// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Diagnostics;
using System.Net.Http;
using Open_Stream.Models;
using Open_Stream.ViewModels;
using Open_Stream.Services;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Navigation;
using Windows.UI.Xaml.Media.Imaging;

namespace Open_Stream;

/// <summary>Owns media preparation, native playback, controller overlays, and resume progress.</summary>
/// <remarks>All asynchronous preparation is tied to the current navigation so a stale request cannot replace a newer source.</remarks>
public sealed partial class PlayerPage : Page
{
    // Each page receives its own torrent lifecycle through the composition root.
    private readonly PlaybackCoordinator _playback = App.PlaybackDependencies.CreateCoordinator();
    private static readonly TimeSpan NativeOpenTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromSeconds(60);
    private readonly Stopwatch _nativeOpenTimer = new();
    private readonly Stopwatch _openTimer = new();
    private LocalTorrentSession? _torrent => _playback.Local.Active;
    private LocalTorrentSession? _preparingTorrent => _playback.Local.Preparing;
    private PlaybackRequest? _request;
    private CancellationTokenSource? _opening;
    private DispatcherTimer? _overlayTimer;
    // Observable state is owned by the view model; native media events remain in the view.
    private readonly PlayerViewModel _viewModel = new();
    // Compiled XAML binding accesses this property directly, including in native AOT builds.
    private PlayerViewModel ViewModel => _viewModel;
    private readonly DispatcherTimer _progressTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Stopwatch _watchClock = Stopwatch.StartNew();
    private PlaybackProgressTracker _watchTracker = new();
    private double _lastWatchSave;
    private long _watchSession;
    private bool _updatingProgress;
    private bool _adjustingSeek;
    private MediaPlaybackItem? _playbackItem;
    private int _selectedSubtitleTrack = -1;
    private readonly DispatcherTimer _loadingTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    /// <summary>
    /// Initialize the playback interface and its event handlers.
    /// </summary>
    public PlayerPage()
    {
        // Native navigation stays in the view; XAML invokes it through a command.
        _viewModel.BackCommand = new Open_Stream.Commands.RelayCommand(() => BackToSources(BackSourcesButton, new RoutedEventArgs()));
        // Commands delegate platform-specific operations to the native media player.
        _viewModel.PlayPauseCommand = new Open_Stream.Commands.RelayCommand(TogglePlayback);
        _viewModel.RewindCommand = new Open_Stream.Commands.RelayCommand(() => SeekBy(TimeSpan.FromSeconds(-10)));
        _viewModel.ForwardCommand = new Open_Stream.Commands.RelayCommand(() => SeekBy(TimeSpan.FromSeconds(10)));
        _viewModel.MuteCommand = new Open_Stream.Commands.RelayCommand(() => MuteClicked(MuteButton, new RoutedEventArgs()));
        // Initialize compiled scalar bindings after the view model and managed commands are ready.
        InitializeComponent();
        PlaybackProgressSlider.IsEnabledChanged += (_, _) => UpdateTransportFocus();
        UpdateTransportFocus();
        // Compiled bindings access ViewModel directly; no managed object is assigned to native DataContext.
        _progressTimer.Tick += (_, _) =>
        {
            // A queued tick can run after the platform closes a playback session.
            if (!_viewModel.Active || !_viewModel.MediaReady) return;
            try
            {
                SampleWatchTime();
                EnsureAudioTrackSelected();
                if (_watchClock.Elapsed.TotalSeconds - _lastWatchSave >= ContinueWatchingPolicy.Current.SaveIntervalSeconds) SaveProgress();
                UpdatePlaybackProgress();
            }
            catch (Exception ex) when (ex is ObjectDisposedException or System.Runtime.InteropServices.COMException)
            {
                _progressTimer.Stop();
                DiagnosticsService.Current.Warn("player", "Playback session unavailable: " + ex.Message);
                if (_viewModel.Active) ShowFailure("Playback was interrupted. Please reopen the stream.");
            }
        };
        _loadingTimer.Tick += (_, _) => UpdateLoadingStatus();
    }

    /// <summary>
    /// Viewport size changed.
    /// </summary>
    private void UpdateTransportFocus() =>
        BackSourcesButton.XYFocusDown = PlaybackProgressSlider.IsEnabled ? PlaybackProgressSlider : PlayPauseButton;

    private void ViewportSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var layout = TvLayout.GetViewportLayout(e.NewSize.Width, e.NewSize.Height);
        var insets = new Thickness(layout.HorizontalInset, layout.VerticalInset,
            layout.HorizontalInset, layout.VerticalInset);
        if (App.IsXbox)
        {
            var (horizontal, vertical) = TvLayout.XboxInsets(e.NewSize.Width, e.NewSize.Height);
            insets = new Thickness(horizontal, vertical, horizontal, vertical);
        }
        // Use effective viewport dimensions so compact windows and TV scaling have the same readable hierarchy.
        var compact = e.NewSize.Width < 760 || e.NewSize.Height < 540;
        // Header and transport bar stay inside the TV-safe area; scrims remain full bleed.
        HeaderBar.Margin = new Thickness(insets.Left, insets.Top, insets.Right, 0);
        PlaybackControls.Margin = new Thickness(insets.Left, 0, insets.Right, insets.Bottom);
        TitleText.FontSize = compact ? 22 : 30;
        StatusOverlay.MaxWidth = Math.Max(1, Math.Min(900, e.NewSize.Width - insets.Left - insets.Right - 180));
        // The hint competes with the centred transport buttons on narrow windows.
        var transportWidth = e.NewSize.Width - insets.Left - insets.Right;
        ControllerHintText.Text = transportWidth < 1000 ? "Y  Options    B  Back" : "LB/RB  10 s    Y  Audio & subtitles    B  Back";
        ControllerHintText.Visibility = transportWidth < 690 ? Visibility.Collapsed : Visibility.Visible;
        // Keep all six playback controls reachable when the window is too narrow for one row.
        var stackTransport = transportWidth < 540;
        Grid.SetRow(SecondaryTransport, stackTransport ? 1 : 0);
        Grid.SetColumn(SecondaryTransport, stackTransport ? 1 : 2);
        SecondaryTransport.HorizontalAlignment = stackTransport ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        SecondaryTransport.Margin = new Thickness(0, stackTransport ? 8 : 0, 0, 0);
        ForwardButton.XYFocusRight = stackTransport ? null : SubtitlesButton;
        SubtitlesButton.XYFocusLeft = stackTransport ? null : ForwardButton;
        RewindButton.XYFocusDown = stackTransport ? SubtitlesButton : null;
        PlayPauseButton.XYFocusDown = stackTransport ? OptionsButton : null;
        ForwardButton.XYFocusDown = stackTransport ? MuteButton : null;
        SubtitlesButton.XYFocusUp = stackTransport ? RewindButton : PlaybackProgressSlider;
        OptionsButton.XYFocusUp = stackTransport ? PlayPauseButton : PlaybackProgressSlider;
        MuteButton.XYFocusUp = stackTransport ? ForwardButton : PlaybackProgressSlider;

        PrimaryTransport.Spacing = compact ? 10 : 20;
        SecondaryTransport.Spacing = compact ? 8 : 14;
        foreach (var button in new[] { RewindButton, PlayPauseButton, ForwardButton, SubtitlesButton, OptionsButton, MuteButton })
        {
            var diameter = ReferenceEquals(button, PlayPauseButton) ? (compact ? 60 : 84)
                : (compact ? 44 : ReferenceEquals(button, RewindButton) || ReferenceEquals(button, ForwardButton) ? 64 : 56);
            button.Width = button.Height = diameter;
            button.CornerRadius = new CornerRadius(diameter / 2);
        }
        UpdateSubtitlePlacement();
        LoadingTitle.FontSize = compact ? 25 : Math.Clamp(e.NewSize.Width * 0.035, 32, 42);
        LoadingStageText.FontSize = compact ? 19 : 25;
        LoadingDetailText.FontSize = compact ? 16 : 18;
        LoadingContent.Spacing = compact ? 12 : 18;
        LoadingPanel.Margin = new Thickness(insets.Left, insets.Top + 64, insets.Right, insets.Bottom);
        LoadingPanel.Padding = new Thickness(compact ? 18 : 36);
        LoadingPanel.MaxHeight = Math.Max(1, e.NewSize.Height - insets.Top - insets.Bottom - 64);
        PlaybackOptionsPanel.Margin = insets;
        PlaybackOptionsPanel.Width = Math.Max(1, Math.Min(560, e.NewSize.Width - insets.Left - insets.Right));
        PlaybackOptionsPanel.MaxHeight = Math.Max(1, Math.Min(820, e.NewSize.Height - insets.Top - insets.Bottom));
        PlaybackOptionsPanel.Padding = new Thickness(compact ? 16 : 24);
    }

    /// <summary>
    /// Handle page activation and initialize the current navigation context.
    /// </summary>
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        App.SavingPlayback += SaveProgress;
        _queue = e.Parameter as PlayerQueue;
        var sourceRequest = _queue?.Request ?? e.Parameter;
        _request = sourceRequest as PlaybackRequest;
        var pending = sourceRequest as StreamPlaybackRequest;
        ApplyCaptionStyle();
        if (_request is null && pending is null) return;
        ResetSubtitleSession();
        _lastAudioTrackCount = -1;
        _viewModel.Active = true;
        _viewModel.MediaReady = _viewModel.Completed = false;
        var opening = new CancellationTokenSource();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(opening.Token);
        _viewModel.Buffering = false;
        _viewModel.PreparationLimit = pending is { ServiceUri: null } ? TimeSpan.FromMinutes(5) : StartupTimeout;
        deadline.CancelAfter(_viewModel.PreparationLimit);
        _opening = opening;

        // Native player setup can fail before the first await on Xbox.
        try
        {
            var title = pending?.Title ?? _request!.Title;
            _viewModel.Title = string.IsNullOrWhiteSpace(title) ? "Video" : title;
            var artwork = pending?.Item?.Background ?? _request?.Item?.Background;
            LoadingBackdrop.Source = Uri.TryCreate(artwork, UriKind.Absolute, out var artworkUri)
                ? new BitmapImage(artworkUri) : null;
            // Start with an indeterminate indicator; the provider may not expose measurable progress.
            _openTimer.Restart();
            ShowLoadingScreen(rebuffering: false);
            SetLoadingStage("Connecting to source", $"Provider: {pending?.Stream.Provider ?? _request?.Source ?? "Unknown source"}");
            Player.MediaPlayer.MediaOpened += MediaOpened;
            Player.MediaPlayer.MediaFailed += MediaFailed;
            Player.MediaPlayer.MediaEnded += MediaEnded;
            Player.MediaPlayer.PlaybackSession.BufferingStarted += BufferingStarted;
            Player.MediaPlayer.PlaybackSession.BufferingEnded += BufferingEnded;
            Player.MediaPlayer.PlaybackSession.PlaybackStateChanged += PlaybackStateChanged;
            Player.MediaPlayer.IsMuted = false;
            Player.MediaPlayer.Volume = 1;
            Player.MediaPlayer.AudioCategory = MediaPlayerAudioCategory.Movie;
            // Back remains reachable while native transport controls are hidden during preparation.
            BackSourcesButton.Focus(FocusState.Programmatic);
            // Yield to the UI before preparing the source so the player can appear immediately.
            await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Low, () => { });
            deadline.Token.ThrowIfCancellationRequested();
            MediaPlaybackItem? localSource = null;
            if (pending is { ServiceUri: null })
            {
                SetLoadingStage("Preparing local torrent", "Connecting to peers and retrieving metadata");
                (_request, localSource) = await _playback.Local.OpenAsync(pending, deadline.Token);
            }
            else if (pending?.ServiceUri is not null)
            {
                SetLoadingStage("Preparing remote stream", $"Waiting for {pending.Stream.Provider} and the playback server");
                _request = await _playback.ResolveRemoteAsync(pending, deadline.Token);
            }
            SetLoadingStage("Checking video source", $"Provider: {_request!.Source}");
            if (pending?.ServiceUri is not null)
                await _playback.ProbeRemoteAsync(_request.Uri, deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            DiagnosticsService.Current.Info("player", $"Open media from {_request.Uri.Host}");
            
            if (localSource is null && PlaybackCoordinator.PreferSoftwareAudio(_request))
            {
                SetLoadingStage("Opening compatible audio", "Decoding stereo audio for this stream");
                try
                {
                    var decoded = await PlaybackCoordinator.OpenSoftwareAudioAsync(_request.Uri, deadline.Token);
                    if (!_viewModel.Active || !ReferenceEquals(_opening, opening))
                    {
                        decoded.Dispose();
                        return;
                    }
                    _compatibilityAudio = decoded;
                    _playbackItem = decoded.CreateMediaPlaybackItem();
                    DiagnosticsService.Current.Info("audio", "Compatibility decoder selected");
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    DiagnosticsService.Current.Warn("audio", $"Software audio open failed (0x{ex.HResult:X8})");
                    _playbackItem = _playback.CreateItem(_request, localSource);
                }
            }
            else
            {
                _playbackItem = _playback.CreateItem(_request, localSource);
            }
            _playbackItem.AudioTracksChanged += AudioTracksChanged;
            _playbackItem.TimedMetadataTracksChanged += TimedMetadataTracksChanged;
            SetLoadingStage("Opening video", "Waiting for the native media player");
            _nativeOpenTimer.Restart();
            Player.AutoPlay = true;
            Player.Source = _playbackItem;
            // Discovery starts after opening the player and never delays playback.
            _ = DiscoverSubtitlesAsync(pending?.Stream ?? _request.Stream);
        }
        catch (OperationCanceledException) when (opening.IsCancellationRequested) { }
        catch (OperationCanceledException)
        {
            if (_viewModel.Active && ReferenceEquals(_opening, opening)) ShowFailure(pending is { ServiceUri: null } ? "Torrent timed out. Try a source with more seeders" : "Playback preparation timed out. Try another source or check the streaming server");
        }
        catch (Exception exception)
        {
            if (_viewModel.Active && ReferenceEquals(_opening, opening)) ShowFailure($"{exception.Message} (0x{exception.HResult:X8})");
            DiagnosticsService.Current.Error("player", $"Open failed: {exception.GetType().Name} (0x{exception.HResult:X8})");
        }
        finally
        {
            if (ReferenceEquals(_opening, opening)) _opening = null;
            opening.Dispose();
        }
    }

    /// <summary>
    /// Handle page deactivation and release page-specific work.
    /// </summary>
    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        App.SavingPlayback -= SaveProgress;
        // Capture the final position before clearing the media source resets it.
        CancelNextEpisode();
        SaveProgress();
        _viewModel.MediaReady = false;
        _nativeOpenTimer.Reset();
        _progressTimer.Stop();
        _viewModel.Active = false;
        ResetSubtitleSession();
        _opening?.Cancel();
        _overlayTimer?.Stop();
        HideLoadingScreen();
        // Continue releasing the source if the native session has already closed.
        try
        {
            Player.MediaPlayer.MediaOpened -= MediaOpened;
            Player.MediaPlayer.MediaFailed -= MediaFailed;
            Player.MediaPlayer.MediaEnded -= MediaEnded;
            Player.MediaPlayer.PlaybackSession.BufferingStarted -= BufferingStarted;
            Player.MediaPlayer.PlaybackSession.BufferingEnded -= BufferingEnded;
            Player.MediaPlayer.PlaybackSession.PlaybackStateChanged -= PlaybackStateChanged;
            Player.MediaPlayer.Pause();
        }
        catch (Exception ex)
        {
            DiagnosticsService.Current.Warn("player", "Player shutdown failed: " + ex.Message);
        }
        if (_playbackItem is not null)
        {
            _playbackItem.AudioTracksChanged -= AudioTracksChanged;
            _playbackItem.TimedMetadataTracksChanged -= TimedMetadataTracksChanged;
            _playbackItem = null;
        }
        PlaybackOptionsPanel.Visibility = Visibility.Collapsed;
        ClearPlayerSource();
        ReleaseCompatibilityAudio();
        ReleaseTorrent();
        base.OnNavigatedFrom(e);
    }

    private void ClearPlayerSource()
    {
        // A failed native player must not prevent the error screen or Back navigation.
        try { Player.Source = null; }
        catch (Exception ex) { DiagnosticsService.Current.Warn("player", "Source reset failed: " + ex.Message); }
    }

    private async void ReleaseTorrent()
    {
        // A late shutdown failure must not escape an async void callback.
        try
        {
            await _playback.Local.CloseAsync();
        }
        catch (Exception ex)
        {
            DiagnosticsService.Current.Warn("player", "Torrent shutdown failed: " + ex.Message);
        }
    }

    /// <summary>
    /// Media opened.
    /// </summary>
    private async void MediaOpened(MediaPlayer sender, object args)
    {
        var elapsed = _openTimer.ElapsedMilliseconds;
        DiagnosticsService.Current.Info("player", $"Media opened in {elapsed} ms");
        try
        {
            await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
            {
                if (!_viewModel.Active) return;
                _nativeOpenTimer.Reset();
                _viewModel.MediaReady = true;
                var duration = sender.PlaybackSession.NaturalDuration;
                _viewModel.Duration = Math.Max(1, duration.TotalSeconds);
                _viewModel.CanSeek = sender.PlaybackSession.CanSeek && duration > TimeSpan.Zero;
                _viewModel.DurationTime = FormatPlaybackTime(duration);
                UpdatePlaybackProgress();
                UpdatePlayPauseButton();
                EnsureAudioTrackSelected();
                UpdateMuteButton();
                BuildPlaybackOptionButtons();
                var savedWatch = _request?.Item is MetaItem watchItem
                    ? PrototypeSettings.GetWatchProgress(watchItem.Type, watchItem.Id, _request.VideoId ?? watchItem.Id)
                    : null;
                _watchSession = _request?.Item is MetaItem sessionItem
                    ? PrototypeSettings.BeginWatchSession(sessionItem, _request.VideoId ?? sessionItem.Id) : 0;
                _watchTracker = new PlaybackProgressTracker(savedWatch?.WatchedRanges);
                _lastWatchSave = _watchClock.Elapsed.TotalSeconds;
                // Resume only after the new source exposes its seek range. Match
                // the episode as well as the title, and reject out-of-range offsets.
                if (_audioRetryPosition is TimeSpan retryPosition)
                {
                    _audioRetryPosition = null;
                    if (sender.PlaybackSession.CanSeek && retryPosition < duration)
                        sender.PlaybackSession.Position = retryPosition;
                }
                else if (Experience.On("Resume", true) && _request?.Item is MetaItem item && sender.PlaybackSession.CanSeek)
                {
                    var progress = PrototypeSettings.GetWatchProgress(item.Type, item.Id, _request.VideoId ?? item.Id);
                    if (progress is not null && progress.PositionSeconds < sender.PlaybackSession.NaturalDuration.TotalSeconds)
                        sender.PlaybackSession.Position = TimeSpan.FromSeconds(progress.PositionSeconds);
                }
                if (RetrySoftwareAudioIfNeeded(missingTracksAreSilent: false)) return;
                RevealOpenedPlayback(elapsed, sender.PlaybackSession.PlaybackState);
            });
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// Media failed.
    /// </summary>
    private async void MediaFailed(MediaPlayer sender, MediaPlayerFailedEventArgs args)
    {
        var detail = string.IsNullOrWhiteSpace(args.ErrorMessage)
            ? args.Error.ToString()
            : $"{args.Error} ({args.ErrorMessage})";
        if (args.ExtendedErrorCode is Exception error) detail += $" 0x{error.HResult:X8}";
        if (_torrent is not null) detail += $" [{_torrent.Container}, {(_viewModel.MediaReady ? "playing" : "opening")}]";
        if (_torrent?.PlaybackError is string io) detail += $" {io}";
        var source = _request?.Uri.Host ?? "unknown source";
        DiagnosticsService.Current.Error("player", $"Media failed: {args.Error}; code={args.ExtendedErrorCode?.HResult:X8}; source={source}");
        try
        {
            await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
            {
                if (_viewModel.Active) ShowFailure(detail);
            });
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>
    /// Show failure.
    /// </summary>
    private void ShowFailure(string message)
    {
        if (TryRecoverSource()) return;
        // Callers marshal failures to the UI thread before touching XAML timers.
        _loadingTimer.Stop();
        _progressTimer.Stop();
        _overlayTimer?.Stop();
        SaveProgress();
        _viewModel.Active = false;
        ResetSubtitleSession();
        _opening?.Cancel();
        _viewModel.MediaReady = false;
        _nativeOpenTimer.Reset();
        ClearPlayerSource();
        ReleaseCompatibilityAudio();
        ReleaseTorrent();
        _viewModel.Buffering = false;
        // Present errors in the same readable card instead of leaving an empty video screen.
        ShowLoadingScreen(rebuffering: false);
        _viewModel.LoadingStage = "Could not play this stream";
        _viewModel.LoadingDetail = message;
        _viewModel.Status = "Playback failed";
        LoadingProgressSection.Visibility = Visibility.Collapsed;
        LoadingStageText.Foreground = PlayerBrush("PlayerErrorBrush");
        LoadingFailureHint.Visibility = Visibility.Visible;
        LoadingArtwork.IsHitTestVisible = true; // Allow scrolling long error details without enabling player controls.
        BackSourcesButton.Focus(FocusState.Keyboard);
    }

    /// <summary>
    /// Media ended.
    /// </summary>
    private async void MediaEnded(MediaPlayer sender, object args)
    {
        DiagnosticsService.Current.Info("player", "Playback ended");
        try
        {
            await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
            {
                if (!_viewModel.Active) return;
                _viewModel.Completed = true;
                SaveProgress();
                _progressTimer.Stop();
                _viewModel.Buffering = false;
                HideLoadingScreen();
                UpdatePlayPauseButton();
                if (StartNextEpisode()) return;
                ShowPlayerMessage("Playback complete. Press A to replay or B to choose another source.", hideAutomatically: false);
                PlayPauseButton.Focus(FocusState.Keyboard);
            });
        }
        catch (OperationCanceledException) { }
    }

    private void SampleWatchTime()
    {
        if (!_viewModel.MediaReady) return;
        var session = Player.MediaPlayer.PlaybackSession;
        _watchTracker.Sample(session.Position.TotalSeconds, _watchClock.Elapsed.TotalSeconds,
            session.PlaybackState == MediaPlaybackState.Playing && !_viewModel.Completed, session.PlaybackRate);
    }

    /// <summary>Persist the current playback position for later resume.</summary>
    private void SaveProgress()
    {
        // Manual playback-lab URLs have no catalog item and stay out of history.
        // Failed opens must not overwrite a previously saved resume position.
        if (!_viewModel.MediaReady || _request?.Item is not MetaItem item) return;
        // The native session or history store can become unavailable during teardown.
        try
        {
            var session = Player.MediaPlayer.PlaybackSession;
            SampleWatchTime();
            PrototypeSettings.SaveWatchProgress(item, _request.VideoId ?? item.Id,
                session.Position.TotalSeconds, session.NaturalDuration.TotalSeconds, _viewModel.Completed, _watchTracker.WatchedSeconds, _watchSession, _watchTracker.Ranges);
            _lastWatchSave = _watchClock.Elapsed.TotalSeconds;
        }
        catch (Exception ex)
        {
            DiagnosticsService.Current.Warn("player", "Could not save progress: " + ex.Message);
        }
    }

    /// <summary>
    /// Buffering started.
    /// </summary>
    private async void BufferingStarted(MediaPlaybackSession sender, object args)
    {
        DiagnosticsService.Current.Info("player", "Buffering started");
        await RunPlaybackUiAsync(() =>
        {
            BeginBuffering();
        });
    }

    /// <summary>
    /// Buffering ended.
    /// </summary>
    private async void BufferingEnded(MediaPlaybackSession sender, object args)
    {
        DiagnosticsService.Current.Info("player", "Buffering ended");
        await RunPlaybackUiAsync(() =>
        {
            EndBuffering();
            EnsureAudioTrackSelected();
            RetrySoftwareAudioIfNeeded();
        });
    }

    /// <summary>
    /// Playback state changed.
    /// </summary>
    private async void PlaybackStateChanged(MediaPlaybackSession sender, object args)
    {
        await RunPlaybackUiAsync(() =>
        {
            if (!_viewModel.Active || _viewModel.Completed) return;
            UpdatePlayPauseButton();
            // Handle state transitions as well as events; this also dismisses buffering on pause.
            if (sender.PlaybackState == MediaPlaybackState.Buffering)
            {
                BeginBuffering();
                return;
            }
            if (_viewModel.Buffering &&
                (sender.PlaybackState == MediaPlaybackState.Playing || sender.PlaybackState == MediaPlaybackState.Paused))
                EndBuffering();
            if (!_viewModel.MediaReady) return;
            if (sender.PlaybackState != MediaPlaybackState.Playing)
            {
                _watchTracker.ResetSample();
                if (sender.PlaybackState == MediaPlaybackState.Paused) SaveProgress();
            }
            if (sender.PlaybackState == MediaPlaybackState.Playing)
                _viewModel.Status = "Playing";
            else if (sender.PlaybackState == MediaPlaybackState.Paused)
                ShowPlayerMessage("Paused", hideAutomatically: false);
        });
    }

    /// <summary>
    /// Dispatch media event UI updates onto the UI thread.
    /// </summary>
    private async Task RunPlaybackUiAsync(Action update)
    {
        try
        {
            await Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
            {
                if (_viewModel.Active) update();
            });
        }
        catch (OperationCanceledException) { }
    }

    // Routed clicks keep ICommand execution managed and avoid WinRT CCW creation under Native AOT.
    private void BackCommandClicked(object sender, RoutedEventArgs e) => _viewModel.BackCommand?.Execute(null);
    private void MuteCommandClicked(object sender, RoutedEventArgs e) => _viewModel.MuteCommand?.Execute(null);

    /// <summary>
    /// Play pause clicked.
    /// </summary>
    private void PlayPauseClicked(object sender, RoutedEventArgs e) => _viewModel.PlayPauseCommand?.Execute(null);

    /// <summary>
    /// Adjust playback position by a relative time offset.
    /// </summary>
    private void RewindClicked(object sender, RoutedEventArgs e) => _viewModel.RewindCommand?.Execute(null);

    /// <summary>
    /// Forward clicked.
    /// </summary>
    private void ForwardClicked(object sender, RoutedEventArgs e) => _viewModel.ForwardCommand?.Execute(null);

    /// <summary>
    /// Mute clicked.
    /// </summary>
    private void MuteClicked(object sender, RoutedEventArgs e)
    {
        Player.MediaPlayer.IsMuted = !Player.MediaPlayer.IsMuted;
        UpdateMuteButton();
        ShowPlayerMessage(Player.MediaPlayer.IsMuted ? "Audio muted" : "Audio on", hideAutomatically: true);
    }

    /// <summary>
    /// Playback progress got focus.
    /// </summary>
    private void PlaybackProgressGotFocus(object sender, RoutedEventArgs e) => _adjustingSeek = true;

    /// <summary>
    /// Playback progress lost focus.
    /// </summary>
    private void PlaybackProgressLostFocus(object sender, RoutedEventArgs e) => _adjustingSeek = false;

    /// <summary>
    /// Playback progress value changed.
    /// </summary>
    private void PlaybackProgressValueChanged(object sender, Windows.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        // Ignore timer-driven binding updates; only a focused, seekable slider may change the media position.
        if (_updatingProgress || !_adjustingSeek || !_viewModel.MediaReady || !Player.MediaPlayer.PlaybackSession.CanSeek)
            return;

        var target = TimeSpan.FromSeconds(Math.Max(0, e.NewValue));
        _watchTracker.ResetSample();
        Player.MediaPlayer.PlaybackSession.Position = target;
        SaveProgress();
        _viewModel.CurrentTime = FormatPlaybackTime(target);
        ShowPlaybackChrome(hideAutomatically: true);
    }

    /// <summary>
    /// Update playback progress.
    /// </summary>
    private void UpdatePlaybackProgress()
    {
        if (!_viewModel.MediaReady) return;
        var session = Player.MediaPlayer.PlaybackSession;
        var position = session.Position;
        var duration = session.NaturalDuration;
        // Prevent programmatic position updates from triggering a seek through the two-way binding.
        _updatingProgress = true;
        try
        {
            if (!_adjustingSeek)
                _viewModel.Position = Math.Clamp(position.TotalSeconds, PlaybackProgressSlider.Minimum, PlaybackProgressSlider.Maximum);
            _viewModel.CurrentTime = FormatPlaybackTime(position);
            _viewModel.DurationTime = FormatPlaybackTime(duration);
        }
        finally
        {
            _updatingProgress = false;
        }
    }

    /// <summary>
    /// Format playback time.
    /// </summary>
    private static string FormatPlaybackTime(TimeSpan time)
    {
        if (time < TimeSpan.Zero || double.IsNaN(time.TotalSeconds) || double.IsInfinity(time.TotalSeconds))
            return "0:00";
        return time.TotalHours >= 1
            ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{(int)time.TotalMinutes}:{time.Seconds:00}";
    }

    /// <summary>
    /// Update play pause button.
    /// </summary>
    private void UpdatePlayPauseButton()
    {
        if (!_viewModel.MediaReady) return;
        if (_viewModel.Completed)
        {
            _viewModel.PlayPauseLabel = "Replay";
            _viewModel.PlayPauseGlyph = PlayerViewModel.ReplayGlyph;
            Windows.UI.Xaml.Automation.AutomationProperties.SetName(PlayPauseButton, "Replay from the beginning");
            return;
        }
        var isPlaying = Player.MediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;
        _viewModel.PlayPauseLabel = isPlaying ? "Pause" : "Play";
        _viewModel.PlayPauseGlyph = isPlaying ? PlayerViewModel.PauseGlyph : PlayerViewModel.PlayGlyph;
        Windows.UI.Xaml.Automation.AutomationProperties.SetName(PlayPauseButton, isPlaying ? "Pause playback" : "Resume playback");
    }

    /// <summary>
    /// Update mute button.
    /// </summary>
    private void UpdateMuteButton()
    {
        _viewModel.MuteLabel = Player.MediaPlayer.IsMuted ? "Unmute" : "Mute";
        _viewModel.MuteGlyph = Player.MediaPlayer.IsMuted ? PlayerViewModel.MutedGlyph : PlayerViewModel.VolumeGlyph;
        Windows.UI.Xaml.Automation.AutomationProperties.SetName(MuteButton, Player.MediaPlayer.IsMuted ? "Unmute audio" : "Mute audio");
        ToolTipService.SetToolTip(MuteButton, _viewModel.MuteLabel);
    }

    /// <summary>
    /// Audio tracks changed.
    /// </summary>
    private void AudioTracksChanged(MediaPlaybackItem sender, Windows.Foundation.Collections.IVectorChangedEventArgs args)
    {
        _ = Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, () =>
        {
            // Ignore delayed notifications from the old playback item.
            if (!_viewModel.Active || !ReferenceEquals(sender, _playbackItem)) return;
            EnsureAudioTrackSelected();
            BuildPlaybackOptionButtons();
            RetrySoftwareAudioIfNeeded();
        });
    }

    /// <summary>
    /// Timed metadata tracks changed.
    /// </summary>
    private void TimedMetadataTracksChanged(MediaPlaybackItem sender, Windows.Foundation.Collections.IVectorChangedEventArgs args)
    {
        _ = Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Normal, BuildPlaybackOptionButtons);
    }

    /// <summary>
    /// Build the available playback option controls.
    /// </summary>
    private void BuildPlaybackOptionButtons()
    {
        if (_playbackItem is null) return;

        // Rebuilding track choices must not drop controller focus after a selection.
        Panel? focusedPanel = null;
        var focusedIndex = -1;
        if (PlaybackOptionsPanel.Visibility == Visibility.Visible && FocusManager.GetFocusedElement() is Button focused)
        {
            foreach (var panel in new Panel[] { AudioTrackOptions, SubtitleTrackOptions, PlaybackSpeedOptions })
            {
                for (var index = 0; index < panel.Children.Count; index++)
                {
                    if (!ReferenceEquals(panel.Children[index], focused)) continue;
                    focusedPanel = panel;
                    focusedIndex = index;
                    break;
                }
                if (focusedPanel is not null) break;
            }
        }

        AudioTrackOptions.Children.Clear();
        if (_playbackItem.AudioTracks.Count == 0)
        {
            AudioTrackOptions.Children.Add(CreateOptionLabel("No audio tracks reported by this stream"));
        }
        else
        {
            for (var index = 0; index < _playbackItem.AudioTracks.Count; index++)
            {
                var trackIndex = index;
                var track = _playbackItem.AudioTracks[index];
                var label = string.IsNullOrWhiteSpace(track.Label) ? $"Audio {index + 1}" : track.Label;
                var button = CreateOptionButton(label, _playbackItem.AudioTracks.SelectedIndex == index);
                button.Click += (_, _) =>
                {
                    if (_playbackItem is null || trackIndex >= _playbackItem.AudioTracks.Count) return;
                    try
                    {
                    _manualAudio = true;
                        _playbackItem.AudioTracks.SelectedIndex = trackIndex;
                        DiagnosticsService.Current.Info("audio", $"Selected track {trackIndex + 1}");
                    }
                    catch (Exception ex)
                    {
                        DiagnosticsService.Current.Warn("audio", $"Track selection failed (0x{ex.HResult:X8})");
                    }
                    BuildPlaybackOptionButtons();
                };
                AudioTrackOptions.Children.Add(button);
            }
        }

        // Native video can play even when its audio codec is unavailable.
        if (CanRetryCompatibilityAudio())
        {
            var retry = CreateOptionButton(_audioRetry is null ? "Fix silent audio (compatibility mode)" : "Preparing compatible audio...", false);
            retry.IsEnabled = _audioRetry is null;
            retry.Click += async (_, _) => await RetryCompatibilityAudioAsync();
            AudioTrackOptions.Children.Add(retry);
        }
        else if (_compatibilityAudio is not null)
        {
            AudioTrackOptions.Children.Add(CreateOptionLabel("Compatibility audio (stereo) enabled"));
        }

        SubtitleTrackOptions.Children.Clear();
        var offButton = CreateOptionButton("Off", _selectedSubtitleTrack < 0 && _selectedExternalSubtitle is null);
        offButton.Click += (_, _) =>
        {
            if (_playbackItem is null) return;
            _manualCaptions = true;
            ClearExternalSubtitle();
            for (uint index = 0; index < _playbackItem.TimedMetadataTracks.Count; index++)
                _playbackItem.TimedMetadataTracks.SetPresentationMode(index, TimedMetadataTrackPresentationMode.Disabled);
            _selectedSubtitleTrack = -1;
            BuildPlaybackOptionButtons();
        };
        SubtitleTrackOptions.Children.Add(offButton);

        var subtitleCount = _playbackItem.TimedMetadataTracks.Count;
        if (subtitleCount == 0)
        {
            SubtitleTrackOptions.Children.Add(CreateOptionLabel("No subtitle tracks reported by this stream"));
        }
        else
        {
            for (var index = 0; index < subtitleCount; index++)
            {
                var trackIndex = index;
                var track = _playbackItem.TimedMetadataTracks[index];
                var label = string.IsNullOrWhiteSpace(track.Label) ? $"Subtitle {index + 1}" : track.Label;
                var button = CreateOptionButton(label, _selectedSubtitleTrack == index);
                button.Click += (_, _) =>
                {
                    if (_playbackItem is null) return;
                    _manualCaptions = true;
                    ClearExternalSubtitle();
                    for (uint trackNumber = 0; trackNumber < _playbackItem.TimedMetadataTracks.Count; trackNumber++)
                        _playbackItem.TimedMetadataTracks.SetPresentationMode(trackNumber,
                            trackNumber == trackIndex ? TimedMetadataTrackPresentationMode.PlatformPresented
                                : TimedMetadataTrackPresentationMode.Disabled);
                    _selectedSubtitleTrack = trackIndex;
                    BuildPlaybackOptionButtons();
                };
                SubtitleTrackOptions.Children.Add(button);
            }
        }

        AppendExternalSubtitleOptions();
        PlaybackSpeedOptions.Children.Clear();
        var currentRate = Player.MediaPlayer.PlaybackSession.PlaybackRate;
        foreach (var speed in new[] { 0.5, 0.75, 1.0, 1.25, 1.5, 2.0 })
        {
            var rate = speed;
            var button = CreateOptionButton($"{speed:0.##}x", Math.Abs(currentRate - speed) < 0.01);
            button.MinWidth = 0;
            button.Padding = new Thickness(6);
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            var speedIndex = PlaybackSpeedOptions.Children.Count;
            Grid.SetRow(button, speedIndex / 3);
            Grid.SetColumn(button, speedIndex % 3);
            button.Click += (_, _) =>
            {
                try
                {
                    Player.MediaPlayer.PlaybackSession.PlaybackRate = rate;
                    BuildPlaybackOptionButtons();
                    _viewModel.Status = $"Playback speed \u00B7 {rate:0.##}x";
                }
                catch (Exception exception)
                {
                    DiagnosticsService.Current.Info("player", $"Playback rate {rate:0.##}x is not supported: {exception.Message}");
                    _viewModel.Status = $"This stream does not support {rate:0.##}x playback";
                }
            };
            PlaybackSpeedOptions.Children.Add(button);
        }

        AppendSourceChoices();
        if (focusedPanel is not null && focusedIndex >= 0 && focusedIndex < focusedPanel.Children.Count
            && focusedPanel.Children[focusedIndex] is Control restored)
            restored.Focus(FocusState.Programmatic);
    }

    /// <summary>
    /// Create option button.
    /// </summary>
    private static Button CreateOptionButton(string label, bool selected)
    {
        var button = new Button
        {
            Content = selected ? $"\u2713  {label}" : label,
            HorizontalAlignment = Windows.UI.Xaml.HorizontalAlignment.Stretch,
            MinHeight = 52,
            CornerRadius = new CornerRadius(12),
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(16, 8, 16, 8),
            FontSize = 17,
            FontWeight = selected ? Windows.UI.Text.FontWeights.Bold : Windows.UI.Text.FontWeights.SemiBold,
            Background = selected ? new Windows.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 173, 140, 255))
                : new Windows.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 48, 34, 63)),
            Foreground = selected ? new Windows.UI.Xaml.Media.SolidColorBrush(Windows.UI.Colors.Black)
                : new Windows.UI.Xaml.Media.SolidColorBrush(Windows.UI.Colors.White)
        };
        Windows.UI.Xaml.Automation.AutomationProperties.SetName(button, selected ? $"{label}, selected" : label);
        return button;
    }

    /// <summary>
    /// Create option label.
    /// </summary>
    private static TextBlock CreateOptionLabel(string text) => new()
    {
        Text = text,
        FontSize = 15,
        TextWrapping = Windows.UI.Xaml.TextWrapping.Wrap,
        Foreground = new Windows.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 185, 196, 210)),
        Margin = new Thickness(4, 6, 4, 6)
    };

    /// <summary>
    /// Toggle playback options.
    /// </summary>
    private void TogglePlaybackOptions(bool focusSubtitles = false)
    {
        if (!_viewModel.MediaReady || LoadingArtwork.Visibility == Visibility.Visible) return;
        var show = PlaybackOptionsPanel.Visibility != Visibility.Visible;
        PlaybackOptionsPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show)
        {
            // The options panel replaces the transport chrome rather than stacking over it.
            _overlayTimer?.Stop();
            SetChromeVisible(false);
            BackSourcesButton.Visibility = Visibility.Collapsed;
            BuildPlaybackOptionButtons();
            // The CC button opens directly on the subtitle selector, including Off.
            var firstOption = focusSubtitles
                ? SubtitleTrackOptions.Children.OfType<Control>().FirstOrDefault()
                : AudioTrackOptions.Children.OfType<Control>().FirstOrDefault();
            firstOption ??= SubtitleTrackOptions.Children.OfType<Control>().FirstOrDefault();
            firstOption?.Focus(FocusState.Keyboard);
        }
        else
        {
            ShowPlaybackChrome(hideAutomatically: true);
            PlayPauseButton.Focus(FocusState.Keyboard);
        }
    }

    // The CC button opens on the subtitle list (including add-on subtitles); the gear opens on audio and speed.
    private void SubtitlesButtonClicked(object sender, RoutedEventArgs e) =>
        TogglePlaybackOptions(focusSubtitles: true);

    private void OptionsButtonClicked(object sender, RoutedEventArgs e) =>
        TogglePlaybackOptions(focusSubtitles: false);

    // A visible Close action also makes the panel usable with mouse and keyboard.
    private void ClosePlaybackOptionsClicked(object sender, RoutedEventArgs e) => CloseOptions();

    /// <summary>
    /// Back to sources.
    /// </summary>
    private void BackToSources(object sender, RoutedEventArgs e)
    {
        if (Frame.CanGoBack) Frame.GoBack();
    }

    /// <summary>
    /// Close options.
    /// </summary>
    internal bool CloseOptions()
    {
        if (CancelNextEpisode()) return true;
        if (PlaybackOptionsPanel.Visibility != Visibility.Visible) return false;
        PlaybackOptionsPanel.Visibility = Visibility.Collapsed;
        ShowPlaybackChrome(hideAutomatically: true);
        PlayPauseButton.Focus(FocusState.Keyboard);
        return true;
    }

    /// <summary>
    /// Routes controller and keyboard input for the custom transport chrome.
    /// </summary>
    /// <remarks>
    /// Native transport controls are disabled, so this handler owns the 10-foot conventions:
    /// the first press reveals the chrome, shoulders and triggers seek, and Y opens subtitles.
    /// System media keys still reach MediaPlayer through its CommandManager.
    /// </remarks>
    private void PlayerPageKeyDown(object sender, Windows.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (CancelNextEpisode()) { e.Handled = true; return; }
        if (e.Key == VirtualKey.GamepadB || e.Key == VirtualKey.Escape)
        {
            if (!CloseOptions() && Frame.CanGoBack)
            {
                Frame.GoBack();
            }
            e.Handled = true;
            return;
        }

        if (e.Key == VirtualKey.GamepadY || e.Key == VirtualKey.C)
        {
            TogglePlaybackOptions(focusSubtitles: true);
            e.Handled = true;
            return;
        }

        if (!_viewModel.MediaReady || LoadingArtwork.Visibility == Visibility.Visible ||
            PlaybackOptionsPanel.Visibility == Visibility.Visible)
            return;

        // Seek shortcuts work whether or not the chrome is visible.
        var seek = e.Key switch
        {
            VirtualKey.GamepadLeftShoulder => -10,
            VirtualKey.GamepadRightShoulder => 10,
            VirtualKey.GamepadLeftTrigger => -60,
            VirtualKey.GamepadRightTrigger => 60,
            _ => 0
        };
        if (seek != 0)
        {
            SeekBy(TimeSpan.FromSeconds(seek));
            e.Handled = true;
            return;
        }

        if (PlayerChrome.Visibility != Visibility.Visible)
        {
            switch (e.Key)
            {
                // Hidden chrome: left/right skip immediately, like other TV players.
                case VirtualKey.GamepadDPadLeft or VirtualKey.Left or VirtualKey.GamepadLeftThumbstickLeft:
                    SeekBy(TimeSpan.FromSeconds(-10));
                    e.Handled = true;
                    return;
                case VirtualKey.GamepadDPadRight or VirtualKey.Right or VirtualKey.GamepadLeftThumbstickRight:
                    SeekBy(TimeSpan.FromSeconds(10));
                    e.Handled = true;
                    return;
                case VirtualKey.Space:
                    TogglePlayback();
                    e.Handled = true;
                    return;
                case VirtualKey.GamepadA or VirtualKey.Enter or VirtualKey.GamepadMenu or VirtualKey.GamepadView
                    or VirtualKey.GamepadDPadUp or VirtualKey.GamepadDPadDown or VirtualKey.Up or VirtualKey.Down
                    or VirtualKey.GamepadLeftThumbstickUp or VirtualKey.GamepadLeftThumbstickDown:
                    // The first press only reveals the controls; it never triggers an action.
                    ShowPlaybackChrome(hideAutomatically: true);
                    e.Handled = true;
                    return;
            }
            return;
        }

        // Any interaction with visible chrome keeps it on screen for another interval.
        HideOverlaySoon();
    }

    /// <summary>Reveals the chrome when the mouse moves over the video.</summary>
    private void PlayerPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerDeviceType != Windows.Devices.Input.PointerDeviceType.Mouse) return;
        if (!_viewModel.MediaReady || LoadingArtwork.Visibility == Visibility.Visible ||
            PlaybackOptionsPanel.Visibility == Visibility.Visible)
            return;
        if (PlayerChrome.Visibility != Visibility.Visible) SetChromeVisible(true, FocusState.Pointer);
        HideOverlaySoon();
    }

    /// <summary>Tapping the video toggles the chrome (touch and mouse).</summary>
    private void PlayerTapped(object sender, TappedRoutedEventArgs e)
    {
        if (!_viewModel.MediaReady || LoadingArtwork.Visibility == Visibility.Visible ||
            PlaybackOptionsPanel.Visibility == Visibility.Visible)
            return;
        if (PlayerChrome.Visibility == Visibility.Visible && IsPlayingNow())
            SetChromeVisible(false);
        else
            ShowPlaybackChrome(hideAutomatically: true);
        e.Handled = true;
    }
    /// <summary>
    /// Toggle playback.
    /// </summary>
    private void TogglePlayback()
    {
        if (!_viewModel.MediaReady) return;
        var session = Player.MediaPlayer.PlaybackSession;
        if (_viewModel.Completed)
        {
            if (session.CanSeek) session.Position = TimeSpan.Zero;
            _viewModel.Completed = false;
            _watchTracker = new PlaybackProgressTracker();
            _lastWatchSave = _watchClock.Elapsed.TotalSeconds;
            _progressTimer.Start();
            Player.MediaPlayer.Play();
            UpdatePlayPauseButton();
            ShowPlayerMessage("Replaying", hideAutomatically: true);
            return;
        }

        if (session.PlaybackState == MediaPlaybackState.Playing || session.PlaybackState == MediaPlaybackState.Buffering)
        {
            Player.MediaPlayer.Pause();
            UpdatePlayPauseButton();
            ShowPlayerMessage("Paused", hideAutomatically: false);
        }
        else
        {
            Player.MediaPlayer.Play();
            UpdatePlayPauseButton();
            ShowPlayerMessage("Playing", hideAutomatically: true);
        }
    }

    /// <summary>
    /// Adjust volume.
    /// </summary>
    private void AdjustVolume(double delta)
    {
        var player = Player.MediaPlayer;
        player.IsMuted = false;
        player.Volume = Math.Clamp(player.Volume + delta, 0, 1);
        UpdateMuteButton();
        var percent = (int)Math.Round(player.Volume * 100);
        ShowPlayerMessage($"Volume \u00B7 {percent}%", hideAutomatically: true);
    }

    /// <summary>
    /// Seek by.
    /// </summary>
    private void SeekBy(TimeSpan offset)
    {
        var session = Player.MediaPlayer.PlaybackSession;
        if (!_viewModel.MediaReady || !session.CanSeek) return;
        var target = session.Position + offset;
        if (target < TimeSpan.Zero) target = TimeSpan.Zero;
        if (session.NaturalDuration > TimeSpan.Zero && target > session.NaturalDuration)
            target = session.NaturalDuration;
        _watchTracker.ResetSample();
        session.Position = target;
        SaveProgress();
        UpdatePlaybackProgress();
        ShowPlayerMessage($"{(offset < TimeSpan.Zero ? "Rewound" : "Skipped forward")} {Math.Abs(offset.TotalSeconds):0} seconds", hideAutomatically: true);
        DiagnosticsService.Current.Info("player", $"Seeked to {target.TotalSeconds:0} seconds");
    }

    /// <summary>
    /// Show playback chrome.
    /// </summary>
    private void ShowPlaybackChrome(bool hideAutomatically)
    {
        // Loading already supplies status and a Back action; avoid overlapping overlays.
        if (LoadingArtwork.Visibility == Visibility.Visible) return;
        SetChromeVisible(true);
        if (hideAutomatically) HideOverlaySoon();
        else _overlayTimer?.Stop();
    }

    /// <summary>
    /// Shows or hides the header and transport bar together.
    /// </summary>
    /// <remarks>
    /// When the chrome appears, controller focus lands on Play/Pause so the D-pad has a predictable
    /// starting point; when it hides, focus returns to the video so the next press reaches the page handler.
    /// </remarks>
    private void SetChromeVisible(bool visible, FocusState focus = FocusState.Keyboard)
    {
        var target = visible ? Visibility.Visible : Visibility.Collapsed;
        var focusedElement = FocusManager.GetFocusedElement() as DependencyObject;
        PlayerChrome.Visibility = target;
        StatusOverlay.Visibility = target;
        BackSourcesButton.Visibility = target;
        UpdateSubtitlePlacement();
        if (visible)
        {
            if (!IsWithin(focusedElement, PlayerChrome) && !IsWithin(focusedElement, HeaderBar))
                PlayPauseButton.Focus(focus);
        }
        else if (focusedElement is null || IsWithin(focusedElement, PlayerChrome) || IsWithin(focusedElement, HeaderBar))
        {
            Player.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>Returns whether an element is the root or one of its visual descendants.</summary>
    private static bool IsWithin(DependencyObject? element, DependencyObject root)
    {
        for (var current = element; current is not null; current = Windows.UI.Xaml.Media.VisualTreeHelper.GetParent(current))
            if (ReferenceEquals(current, root)) return true;
        return false;
    }

    /// <summary>Raises external subtitles above the transport bar while it is visible.</summary>
    private void UpdateSubtitlePlacement()
    {
        var bottom = 100.0;
        if (PlayerChrome.Visibility == Visibility.Visible)
        {
            var controlsHeight = PlaybackControls.ActualHeight > 0 ? PlaybackControls.ActualHeight : 150;
            bottom = Math.Max(bottom, controlsHeight + PlaybackControls.Margin.Bottom + 24);
        }
        var margin = ExternalSubtitleSurface.Margin;
        ExternalSubtitleSurface.Margin = new Thickness(margin.Left, margin.Top, margin.Right, bottom);
    }

    /// <summary>Resolves a design token from the application resources.</summary>
    private static Windows.UI.Xaml.Media.Brush PlayerBrush(string key) =>
        (Windows.UI.Xaml.Media.Brush)Application.Current.Resources[key];

    /// <summary>True only while media is actively playing (not paused, buffering or finished).</summary>
    private bool IsPlayingNow() =>
        _viewModel.MediaReady && !_viewModel.Completed &&
        Player.MediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;

    /// <summary>
    /// Show player message.
    /// </summary>
    private void ShowPlayerMessage(string message, bool hideAutomatically)
    {
        if (LoadingArtwork.Visibility == Visibility.Visible) return;
        _viewModel.Status = message;
        // Never pull focus out of an open options panel (e.g. a pause event while choosing a track).
        if (PlaybackOptionsPanel.Visibility == Visibility.Visible) return;
        SetChromeVisible(true);
        if (hideAutomatically) HideOverlaySoon();
        else _overlayTimer?.Stop();
    }

    /// <summary>
    /// Whether the chrome must stay visible: paused, finished, buffering or choosing options.
    /// </summary>
    private bool ShouldKeepChromeVisible() =>
        PlaybackOptionsPanel.Visibility == Visibility.Visible || !IsPlayingNow() || _viewModel.Buffering;

    /// <summary>
    /// Schedule the playback overlay to hide after interaction.
    /// </summary>
    private void HideOverlaySoon()
    {
        _overlayTimer?.Stop();
        if (LoadingArtwork.Visibility == Visibility.Visible) return;
        _overlayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _overlayTimer.Tick += (_, _) =>
        {
            _overlayTimer.Stop();
            // Paused, finished and buffering states keep the chrome until playback resumes.
            if (ShouldKeepChromeVisible()) return;
            SetChromeVisible(false);
        };
        _overlayTimer.Start();
    }
    /// <summary>Shows a single non-interactive loading surface while keeping Back accessible.</summary>
    private void ShowLoadingScreen(bool rebuffering)
    {
        _overlayTimer?.Stop();
        // Loading owns the screen until video is ready; the transport chrome stays hidden below it.
        PlaybackOptionsPanel.Visibility = Visibility.Collapsed;
        RebufferIndicator.Visibility = Visibility.Collapsed;
        RebufferRing.IsActive = false;
        LoadingBackdrop.Visibility = Visibility.Visible;
        LoadingArtwork.IsHitTestVisible = false;
        LoadingArtwork.Visibility = Visibility.Visible;
        LoadingProgressSection.Visibility = Visibility.Visible;
        LoadingStageText.Foreground = PlayerBrush("PlayerStageBrush");
        LoadingFailureHint.Visibility = Visibility.Collapsed;
        // The loading card already shows the title, so only the Back action remains in the header.
        PlayerChrome.Visibility = Visibility.Collapsed;
        StatusOverlay.Visibility = Visibility.Collapsed;
        BackSourcesButton.Visibility = Visibility.Visible;
        // Only startup and terminal errors own the loading surface.
    }

    /// <summary>Stops periodic loading updates and restores the video surface.</summary>
    private void HideLoadingScreen()
    {
        _loadingTimer.Stop();
        LoadingArtwork.Visibility = Visibility.Collapsed;
        RebufferIndicator.Visibility = Visibility.Collapsed;
        RebufferRing.IsActive = false;
        // Restore the transport chrome only for an active, playable source.
        if (!_viewModel.Active || !_viewModel.MediaReady)
        {
            PlayerChrome.Visibility = Visibility.Collapsed;
            StatusOverlay.Visibility = Visibility.Collapsed;
            return;
        }
        var backHadFocus = BackSourcesButton.FocusState != FocusState.Unfocused;
        SetChromeVisible(true);
        // Move the controller from the loading screen's Back action to the transport bar.
        if (backHadFocus) PlayPauseButton.Focus(FocusState.Keyboard);
    }

    /// <summary>Shows the opened video and starts progress tracking after native or fallback audio is ready.</summary>
    private void RevealOpenedPlayback(long? elapsedMs = null, MediaPlaybackState? state = null)
    {
        HideLoadingScreen();
        _viewModel.Buffering = false;
        _progressTimer.Start();
        // Preserve user-selected volume and mute state across decoder retries.
        // The native media pipeline already buffers decoded samples.
        // Do not pause it waiting for a second compressed-byte buffer.
        Player.MediaPlayer.Play();
        var elapsed = elapsedMs ?? _openTimer.ElapsedMilliseconds;
        _viewModel.Status = $"Playing \u00B7 opened in {elapsed} ms \u00B7 {_request?.Source}";
        // Some sources enter buffering immediately after MediaOpened.
        if ((state ?? Player.MediaPlayer.PlaybackSession.PlaybackState) == MediaPlaybackState.Buffering) BeginBuffering();
        else HideOverlaySoon();
    }

    /// <summary>Begins one buffering interval without resetting its clock on duplicate events.</summary>
    private void BeginBuffering()
    {
        if (!_viewModel.Active || !_viewModel.MediaReady || _viewModel.Completed || _viewModel.Buffering) return;
        _viewModel.Buffering = true;
        // Keep video, controls and the currently focused option visible.
        RebufferIndicator.Visibility = Visibility.Visible;
        RebufferRing.IsActive = true;
        SetLoadingStage("Buffering video", "Waiting for enough video data to resume");
        UpdateLoadingStatus();
    }

    /// <summary>Dismisses the loading surface without forcing a playback state change.</summary>
    private void EndBuffering()
    {
        if (!_viewModel.Buffering) return;
        _viewModel.Buffering = false;
        _loadingTimer.Stop();
        RebufferIndicator.Visibility = Visibility.Collapsed;
        RebufferRing.IsActive = false;
        _viewModel.Status = Player.MediaPlayer.PlaybackSession.PlaybackState == MediaPlaybackState.Paused ? "Paused" : "Playing";
        HideOverlaySoon();
    }

    /// <summary>Updates the current loading operation and resets its progress estimate.</summary>
    private void SetLoadingStage(string stage, string detail)
    {
        _viewModel.LoadingStage = stage;
        _viewModel.LoadingDetail = detail;
        _viewModel.LoadingStartedAt = DateTimeOffset.UtcNow;
        _viewModel.LoadingElapsed = "Elapsed " + FormatPlaybackTime(_viewModel.Buffering ? TimeSpan.Zero : _openTimer.Elapsed);
        _viewModel.SetLoadingProgress(null, "Buffer", "Waiting for data");
        _loadingTimer.Start();
    }

    /// <summary>Reads the native player's measured buffer fraction only while it is buffering.</summary>
    private double? GetNativeBufferPercent()
    {
        var session = Player.MediaPlayer.PlaybackSession;
        if (session.PlaybackState != MediaPlaybackState.Buffering) return null;
        var fraction = session.BufferingProgress;
        // Zero can indicate that the native source supplies no progress information.
        return double.IsFinite(fraction) && fraction > 0 && fraction <= 1 ? fraction * 100 : null;
    }

    /// <summary>
    /// Update loading status.
    /// </summary>
    private void UpdateLoadingStatus()
    {
        if (!_viewModel.Active) return;
        if ((_preparingTorrent ?? _torrent)?.FatalError is string torrentError)
        {
            ShowFailure(torrentError);
            return;
        }

        if (_viewModel.MediaReady)
        {
            if (!_viewModel.Buffering) return;
            // A delayed native event must not leave an old buffering overlay on a playing or paused stream.
            var state = Player.MediaPlayer.PlaybackSession.PlaybackState;
            if (state == MediaPlaybackState.Playing || state == MediaPlaybackState.Paused)
            {
                EndBuffering();
                return;
            }
            if (_torrent?.PlaybackError is string readError) { ShowFailure(readError); return; }
            _viewModel.LoadingElapsed = "Elapsed " + FormatPlaybackTime(DateTimeOffset.UtcNow - _viewModel.LoadingStartedAt);
            _viewModel.LoadingDetail = _torrent?.ProgressText ?? "Waiting for enough video data to resume";
            // For remote playback the native player owns the buffer; avoid inventing server peer statistics.
            _viewModel.SetLoadingProgress(GetNativeBufferPercent(), "Player buffer", "Waiting for video data");
            return;
        }

        _viewModel.LoadingElapsed = "Elapsed " + FormatPlaybackTime(_openTimer.Elapsed);
        if (_preparingTorrent is { } preparing)
        {
            _viewModel.LoadingDetail = preparing.ProgressText;
            _viewModel.SetLoadingProgress(preparing.StartupPercent, "Initial buffer", "Waiting for peers and metadata");
        }
        else if (_nativeOpenTimer.IsRunning)
        {
            _viewModel.SetLoadingProgress(GetNativeBufferPercent(), "Player buffer", "Opening media");
            if (_torrent is { } local) _viewModel.LoadingDetail = local.ProgressText;
        }

        if (!_nativeOpenTimer.IsRunning && _openTimer.Elapsed >= _viewModel.PreparationLimit)
        {
            ShowFailure(_preparingTorrent is null ? "Playback startup exceeded 60 seconds" : "Torrent timed out waiting for peers or video data. Try a source with more seeders");
            return;
        }
        if (_nativeOpenTimer.IsRunning && _nativeOpenTimer.Elapsed >= (_torrent is null ? NativeOpenTimeout : TimeSpan.FromMinutes(2)))
        {
            ShowFailure("The media player timed out opening this video");
            return;
        }
    }
}
