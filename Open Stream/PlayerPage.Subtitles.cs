// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the full terms.

using Open_Stream.Models;
using Open_Stream.Services;
using Windows.Media.Playback;
using Windows.UI.Xaml;

namespace Open_Stream;

public sealed partial class PlayerPage
{
    private static readonly HttpClient SubtitleHttp = new() {
        Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 2 * 1024 * 1024
    };
    private readonly StremioAddonClient _subtitleClient = new();
    private CancellationTokenSource? _subtitleDiscovery;
    private CancellationTokenSource? _subtitleDownload;
    private DispatcherTimer? _subtitleTimer;
    private readonly List<SubtitleItem> _externalSubtitles = new();
    private IReadOnlyList<SubtitleCue> _subtitleCues = Array.Empty<SubtitleCue>();
    private SubtitleItem? _selectedExternalSubtitle;
    private string _subtitleStatus = "";
    private string _subtitleDiscoveryStatus = "";

    private void ResetSubtitleSession()
    {
        _subtitleDiscovery?.Cancel();
        _subtitleDiscovery = null;
        ClearExternalSubtitle();
        _externalSubtitles.Clear();
        _selectedSubtitleTrack = -1;
        _subtitleStatus = "";
        _subtitleDiscoveryStatus = "";
    }

    private void ClearExternalSubtitle()
    {
        _subtitleDownload?.Cancel();
        _subtitleDownload = null;
        _subtitleTimer?.Stop();
        _subtitleCues = Array.Empty<SubtitleCue>();
        _selectedExternalSubtitle = null;
        ExternalSubtitleSurface.Visibility = Visibility.Collapsed;
        ExternalSubtitleText.Text = "";
    }

    private async Task DiscoverSubtitlesAsync(StreamItem? selectedStream)
    {
        var item = _request?.Item;
        if (item is null && selectedStream is null) return;
        var request = new CancellationTokenSource();
        _subtitleDiscovery?.Cancel();
        _subtitleDiscovery = request;
        _subtitleDiscoveryStatus = "Finding installed add-on subtitles...";
        try
        {
            // Stream-provided subtitle links are usable even without a dedicated add-on.
            var embeddedLinks = selectedStream?.Subtitles ?? new();
            foreach (var candidate in embeddedLinks)
                candidate.Provider = selectedStream?.Provider ?? "Stream";
            var removed = PrototypeSettings.GetRemovedAddonUrls();
            var addons = PrototypeSettings.GetStreamAddons().Concat(PrototypeSettings.GetMetadataAddons())
                .Where(addon => !removed.Contains(addon.ManifestUri.AbsoluteUri.TrimEnd('/')))
                .DistinctBy(addon => addon.ManifestUri.AbsoluteUri).ToArray();
            var videoId = _request?.VideoId ?? item?.Id;
            AddSubtitleResults(embeddedLinks);
            if (item is not null && !string.IsNullOrWhiteSpace(videoId))
            {
                await foreach (var tracks in _subtitleClient.GetInstalledSubtitlesAsync(
                    addons, item.Type, videoId, selectedStream?.BehaviorHints, request.Token))
                {
                    if (request.IsCancellationRequested || !_viewModel.Active || !ReferenceEquals(_subtitleDiscovery, request)) return;
                    // Append each provider immediately, without resetting selected tracks or waiting for slow add-ons.
                    if (AddSubtitleResults(tracks)) BuildPlaybackOptionButtons();
                }
            }
            if (request.IsCancellationRequested || !_viewModel.Active || !ReferenceEquals(_subtitleDiscovery, request)) return;
            _subtitleDiscoveryStatus = _externalSubtitles.Count == 0
                ? "No matching installed add-on subtitles found"
                : "";
            if (!_manualCaptions && _selectedExternalSubtitle is null && _subtitleDownload is null &&
                _externalSubtitles.Find(s => Services.Experience.Match(s.Lang, Services.Experience.Get("Captions"))) is { } match)
                await SelectExternalSubtitleAsync(match);
            BuildPlaybackOptionButtons();
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            if (_viewModel.Active && ReferenceEquals(_subtitleDiscovery, request))
            {
                _subtitleDiscoveryStatus = "Some installed add-ons could not be searched.";
                BuildPlaybackOptionButtons();
            }
            DiagnosticsService.Current.Warn("subtitles", exception.GetType().Name);
        }
        finally
        {
            if (ReferenceEquals(_subtitleDiscovery, request))
            {
                _subtitleDiscovery = null;
                if (_viewModel.Active) BuildPlaybackOptionButtons();
            }
            request.Dispose();
        }
    }

    /// <summary>Adds each provider's unique tracks with an independent display limit.</summary>
    private bool AddSubtitleResults(IEnumerable<SubtitleItem> tracks)
    {
        var known = _externalSubtitles.Select(item => item.Url).ToHashSet(StringComparer.Ordinal);
        var added = tracks.Where(candidate => candidate is not null &&
            Uri.TryCreate(candidate.Url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            .DistinctBy(candidate => candidate.Url)
            .Where(candidate => known.Add(candidate.Url))
            .OrderByDescending(candidate => candidate.Lang is "eng" or "en")
            .Take(100).ToArray();
        _externalSubtitles.AddRange(added);
        return added.Length > 0;
    }

    /// <summary>Explicit title-only lookup with the official provider in addition to installed add-ons.</summary>
    private async Task FindOpenSubtitlesAsync()
    {
        if (!_viewModel.Active || _subtitleDiscovery is not null || _request?.Item is not MetaItem item) return;
        var videoId = _request.VideoId ?? item.Id;
        if (string.IsNullOrWhiteSpace(videoId)) return;

        var request = new CancellationTokenSource();
        _subtitleDiscovery = request;
        _subtitleDiscoveryStatus = "Searching OpenSubtitles...";
        BuildPlaybackOptionButtons();
        try
        {
            // The user's explicit search shares only the title/episode ID, not torrent or account data.
            var matches = await _subtitleClient.GetSubtitlesAsync(
                new AddonEndpoint("OpenSubtitles v3", StremioAddonClient.OpenSubtitlesManifest),
                item.Type, videoId, null, request.Token);
            if (!_viewModel.Active || !ReferenceEquals(_subtitleDiscovery, request) || request.IsCancellationRequested) return;
            AddSubtitleResults(matches);
            _subtitleDiscoveryStatus = matches.Count == 0
                ? "OpenSubtitles has no matching tracks for this title or episode."
                : "";
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (_viewModel.Active && ReferenceEquals(_subtitleDiscovery, request))
                _subtitleDiscoveryStatus = "OpenSubtitles could not be reached. Try again.";
            DiagnosticsService.Current.Warn("subtitles", $"OpenSubtitles lookup failed: {exception.GetType().Name}");
        }
        finally
        {
            if (ReferenceEquals(_subtitleDiscovery, request))
            {
                _subtitleDiscovery = null;
                if (_viewModel.Active) BuildPlaybackOptionButtons();
            }
            request.Dispose();
        }
    }

    private void AppendExternalSubtitleOptions()
    {
        if (_subtitleStatus.Length > 0) SubtitleTrackOptions.Children.Add(CreateOptionLabel(_subtitleStatus));
        if (_subtitleDiscoveryStatus.Length > 0) SubtitleTrackOptions.Children.Add(CreateOptionLabel(_subtitleDiscoveryStatus));
        // Offer the manual provider even when another installed add-on returned tracks.
        if (_subtitleDiscovery is null && _request?.Item is MetaItem &&
            !_externalSubtitles.Any(item => item.Provider.Equals("OpenSubtitles v3", StringComparison.OrdinalIgnoreCase)))
        {
            var find = CreateOptionButton("Find subtitles with OpenSubtitles", false);
            find.Click += async (_, _) => await FindOpenSubtitlesAsync();
            SubtitleTrackOptions.Children.Add(find);
            SubtitleTrackOptions.Children.Add(CreateOptionLabel("Searches OpenSubtitles using this title or episode ID."));
        }
        if (_externalSubtitles.Count == 0) return;

        SubtitleTrackOptions.Children.Add(CreateOptionLabel("Add-on subtitles"));
        var languageCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in _externalSubtitles)
        {
            var language = candidate.Lang switch
            {
                "eng" or "en" => "English", "spa" or "es" => "Spanish",
                "fra" or "fre" or "fr" => "French", "deu" or "ger" or "de" => "German",
                "por" or "pt" => "Portuguese", "ita" or "it" => "Italian",
                "" => "Unknown language", _ => candidate.Lang
            };
            var key = $"{language} - {candidate.Provider}";
            languageCounts.TryGetValue(key, out var number);
            languageCounts[key] = ++number;
            var label = $"{candidate.Label ?? language} - {candidate.Provider} ({number})";
            var button = CreateOptionButton(label, ReferenceEquals(candidate, _selectedExternalSubtitle));
            button.Click += async (_, _) => { _manualCaptions = true; await SelectExternalSubtitleAsync(candidate); };
            SubtitleTrackOptions.Children.Add(button);
        }
    }

    private async Task SelectExternalSubtitleAsync(SubtitleItem candidate)
    {
        _subtitleDownload?.Cancel();
        var request = new CancellationTokenSource();
        _subtitleDownload = request;
        _subtitleStatus = "Downloading subtitle...";
        BuildPlaybackOptionButtons();
        try
        {
            // Download only the selected subtitle. A failed download never stops video playback.
            var content = await SubtitleHttp.GetStringAsync(new Uri(candidate.Url), request.Token);
            var cues = await Task.Run(() => SubtitleText.Parse(content), request.Token);
            if (cues.Count == 0) throw new InvalidDataException("No supported SRT or WebVTT cues.");
            if (!_viewModel.Active || !ReferenceEquals(_subtitleDownload, request) || _playbackItem is null) return;
            for (uint i = 0; i < _playbackItem.TimedMetadataTracks.Count; i++)
                _playbackItem.TimedMetadataTracks.SetPresentationMode(i, TimedMetadataTrackPresentationMode.Disabled);
            _selectedSubtitleTrack = -1;
            _selectedExternalSubtitle = candidate;
            _subtitleCues = cues;
            _subtitleStatus = "";
            if (_subtitleTimer is null)
            {
                _subtitleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                _subtitleTimer.Tick += (_, _) => UpdateExternalSubtitle();
            }
            UpdateExternalSubtitle();
            _subtitleTimer.Start();
            BuildPlaybackOptionButtons();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception exception)
        {
            if (_viewModel.Active && ReferenceEquals(_subtitleDownload, request))
            {
                _subtitleStatus = "Subtitle unavailable. Try another track (SRT or WebVTT).";
                BuildPlaybackOptionButtons();
            }
            DiagnosticsService.Current.Warn("subtitles", $"Subtitle download failed: {exception.GetType().Name}");
        }
        finally
        {
            if (ReferenceEquals(_subtitleDownload, request)) _subtitleDownload = null;
            request.Dispose();
        }
    }

    private void UpdateExternalSubtitle()
    {
        if (!_viewModel.Active || !_viewModel.MediaReady || _viewModel.Completed)
        {
            ExternalSubtitleSurface.Visibility = Visibility.Collapsed;
            return;
        }
        var text = SubtitleText.At(_subtitleCues, Player.MediaPlayer.PlaybackSession.Position - _captionDelay);
        if (ExternalSubtitleText.Text != text) ExternalSubtitleText.Text = text;
        ExternalSubtitleSurface.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
