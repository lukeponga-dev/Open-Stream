// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only

using Open_Stream.Services;
using Windows.Media.Playback;
using Windows.UI.Xaml;

namespace Open_Stream;

public sealed partial class PlayerPage
{
    private FFmpegInteropX.FFmpegMediaSource? _compatibilityAudio;
    private CancellationTokenSource? _audioRetry;
    private TimeSpan? _audioRetryPosition;
    private int _lastAudioTrackCount = -1;

    /// <summary>Restore a valid audio choice without overriding an existing selection.</summary>
    private void EnsureAudioTrackSelected()
    {
        if (!_viewModel.Active || _playbackItem is null) return;
        try
        {
            var tracks = _playbackItem.AudioTracks;
            if (tracks.Count != _lastAudioTrackCount)
            {
                _lastAudioTrackCount = tracks.Count;
                // A manual selection always wins over a late-arriving language match.
                if (!_manualAudio)
                    for (int n = 0; n < tracks.Count; n++)
                        if (Services.Experience.Match(tracks[n].Language, Services.Experience.Get("Audio")))
                        { tracks.SelectedIndex = n; break; }
                DiagnosticsService.Current.Info("audio", $"Audio tracks: {tracks.Count}; selected: {tracks.SelectedIndex}");
            }
            var fallback = AudioTrackSelection.FallbackIndex(tracks.Count, tracks.SelectedIndex);
            if (fallback is int index) tracks.SelectedIndex = index;
        }
        catch (Exception ex)
        {
            DiagnosticsService.Current.Warn("audio", $"Audio track recovery failed (0x{ex.HResult:X8})");
        }
    }

    private bool CanRetryCompatibilityAudio() => _viewModel.Active && _viewModel.MediaReady &&
        _compatibilityAudio is null && _torrent is null && _request?.Uri.Scheme is "http" or "https";

    /// <summary>Native playback can expose a selected track that still produces no sound.</summary>
    private bool NativeAudioNeedsSoftwareDecoder(bool missingTracksAreSilent)
    {
        if (_playbackItem is null) return false;
        try
        {
            var tracks = _playbackItem.AudioTracks;
            // Tracks can arrive after MediaOpened; only treat an empty list as silence once notifications settle.
            if (tracks.Count == 0) return missingTracksAreSilent;
            var index = tracks.SelectedIndex;
            if (index < 0 || index >= tracks.Count) return true;
            return StreamAudioSupport.NativeSubtypeNeedsSoftware(tracks[(int)index].GetEncodingProperties()?.Subtype);
        }
        catch (Exception ex)
        {
            DiagnosticsService.Current.Warn("audio", $"Audio format check failed (0x{ex.HResult:X8})");
            return false;
        }
    }

    private bool RetrySoftwareAudioIfNeeded(bool missingTracksAreSilent = true)
    {
        if (!CanRetryCompatibilityAudio() || _audioRetry is not null ||
            !NativeAudioNeedsSoftwareDecoder(missingTracksAreSilent)) return false;
        DiagnosticsService.Current.Info("audio", "Native audio needs the compatibility decoder");
        _ = RetryCompatibilityAudioAsync();
        return true;
    }

    /// <summary>Prepare an alternative decoder before replacing the working video source.</summary>
    private async Task RetryCompatibilityAudioAsync()
    {
        if (_audioRetry is not null) return;
        if (!CanRetryCompatibilityAudio() || _playbackItem is null)
        {
            if (_viewModel.Active && _viewModel.MediaReady && LoadingArtwork.Visibility == Visibility.Visible)
                RevealOpenedPlayback();
            return;
        }
        var original = _playbackItem;
        var uri = _request!.Uri;
        using var retry = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        _audioRetry = retry;
        FFmpegInteropX.FFmpegMediaSource? decoded = null;
        BuildPlaybackOptionButtons();
        try
        {
            decoded = await PlaybackCoordinator.OpenSoftwareAudioAsync(uri, retry.Token);
            retry.Token.ThrowIfCancellationRequested();
            if (!_viewModel.Active || !ReferenceEquals(_playbackItem, original)) return;
            var replacement = decoded.CreateMediaPlaybackItem();
            _audioRetryPosition = Player.MediaPlayer.PlaybackSession.Position;
            SaveProgress();
            _progressTimer.Stop();
            Player.MediaPlayer.Pause();
            original.AudioTracksChanged -= AudioTracksChanged;
            original.TimedMetadataTracksChanged -= TimedMetadataTracksChanged;
            _playbackItem = replacement;
            replacement.AudioTracksChanged += AudioTracksChanged;
            replacement.TimedMetadataTracksChanged += TimedMetadataTracksChanged;
            _selectedSubtitleTrack = -1;
            _compatibilityAudio = decoded;
            decoded = null;
            _lastAudioTrackCount = -1;
            _viewModel.MediaReady = _viewModel.Completed = false;
            _viewModel.Buffering = false;
            _nativeOpenTimer.Restart();
            _openTimer.Restart();
            // This is a deliberate reopen, not ordinary rebuffering.
            ShowLoadingScreen(rebuffering: false);
            SetLoadingStage("Opening compatible audio", "Reopening the current stream with stereo audio");
            Player.Source = replacement;
            DiagnosticsService.Current.Info("audio", "Compatibility decoder selected");
        }
        catch (Exception ex)
        {
            if (!ReferenceEquals(_audioRetry, retry) || !_viewModel.Active) return;
            if (ReferenceEquals(_playbackItem, original))
            {
                PlaybackOptionsPanel.Visibility = Visibility.Collapsed;
                DiagnosticsService.Current.Warn("audio", $"Compatibility retry failed (0x{ex.HResult:X8})");
                // MediaOpened leaves the loading surface up while a retry is pending.
                if (LoadingArtwork.Visibility == Visibility.Visible) RevealOpenedPlayback();
                else ShowPlayerMessage("Compatible audio unavailable. Try another audio track or source.", hideAutomatically: true);
            }
            else if (_viewModel.Active)
                ShowFailure("Could not open compatible audio. Choose another source.");
        }
        finally
        {
            decoded?.Dispose();
            if (ReferenceEquals(_audioRetry, retry))
            {
                _audioRetry = null;
                if (_viewModel.Active) BuildPlaybackOptionButtons();
            }
        }
    }

    /// <summary>Cancel pending decoder work and release the owned decoder after detaching its media source.</summary>
    private void ReleaseCompatibilityAudio()
    {
        _audioRetry?.Cancel();
        _audioRetry = null;
        _audioRetryPosition = null;
        _compatibilityAudio?.Dispose();
        _compatibilityAudio = null;
    }
}
