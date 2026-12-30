// Open Stream | GPL-3.0-only
using System;
using System.Linq;
using System.Threading;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI;
using Open_Stream.Models;
using Open_Stream.Services;

namespace Open_Stream;

// Only carry sources resolved for the current video. Never reuse them for a new episode.
internal sealed record PlayerQueue(object Request, StreamItem[] Sources, string[] Episodes, int Attempts = 0);
public sealed partial class PlayerPage
{
    private PlayerQueue? _queue;
    private bool _manualAudio, _manualCaptions;
    private CancellationTokenSource? _nextEpisode;
    private TimeSpan _captionDelay;

    private void ApplyCaptionStyle()
    {
        ExternalSubtitleText.FontSize = Experience.Get("Size") switch { "Small" => 23, "Large" => 40, "Extra large" => 48, _ => 30 };
        ExternalSubtitleText.Foreground = new SolidColorBrush(Experience.Get("Colour") switch {
            "Yellow" => Colors.Yellow, "Cyan" => Colors.Cyan, _ => Colors.White });
        ExternalSubtitleSurface.Background = new SolidColorBrush(Experience.Get("Background") switch {
            "Black" => Colors.Black, "Clear" => Colors.Transparent, _ => Color.FromArgb(165,0,0,0) });
        int.TryParse(Experience.Get("Delay"), out var delay);
        _captionDelay = TimeSpan.FromMilliseconds(Math.Clamp(delay, -5000, 5000));
    }

    private StreamItem? CurrentStream => _queue?.Request switch {
        PlaybackRequest r => r.Stream, StreamPlaybackRequest p => p.Stream, _ => null };
    private MetaItem? CurrentTitle => _queue?.Request switch {
        PlaybackRequest r => r.Item, StreamPlaybackRequest p => p.Item, _ => null };
    private string? CurrentVideo => _queue?.Request switch {
        PlaybackRequest r => r.VideoId, StreamPlaybackRequest p => p.VideoId, _ => null };

    private void AppendSourceChoices()
    {
        if (_queue is null || _queue.Sources.Length < 2) return;
        AudioTrackOptions.Children.Add(CreateOptionLabel("Switch source"));
        // Bound the number of controls created on each native track update.
        foreach (var source in _queue.Sources.Where(s => s != CurrentStream).Take(12))
        {
            var button = CreateOptionButton($"{source.Provider}  ·  {source.CardQuality}", false);
            button.Click += (_, _) => SwitchSource(source, _queue.Sources, CurrentVideo, 0);
            AudioTrackOptions.Children.Add(button);
        }
    }

    private bool SwitchSource(StreamItem source, StreamItem[] choices, string? id, int attempts)
    {
        if (!_viewModel.Active || _queue is null || CurrentTitle is not {} title || id is null || !ReferenceEquals(Frame?.Content, this)) return false;
        try
        {
            object request;
            if (source.Resolution.Kind == StreamResolutionKind.NativeDirect && source.Resolution.PlaybackUri is Uri uri)
                request = new PlaybackRequest(uri, title.Name, source.Provider, title, id, source);
            else if (source.Resolution.Kind == StreamResolutionKind.RequiresStreamingService)
                request = new StreamPlaybackRequest(source, PrototypeSettings.GetStreamingServiceUrl(), title.Name, title, id);
            else return false;
            // Reuse normal teardown and startup so torrent sessions and native events remain isolated.
            var frame = Frame;
            if (!frame.Navigate(typeof(PlayerPage), new PlayerQueue(request, choices, _queue.Episodes, attempts))) return false;
            if (frame.BackStack.Count > 0 && frame.BackStack.Last().SourcePageType == typeof(PlayerPage))
                frame.BackStack.RemoveAt(frame.BackStack.Count - 1);
            return true;
        }
        catch (Exception ex) { DiagnosticsService.Current.Warn("player", $"Switch failed 0x{ex.HResult:X8}"); return false; }
    }

    private bool TryRecoverSource()
    {
        // One retry per selection, restricted to the same delivery mode.
        if (_queue is not { Attempts: 0 } || !Experience.On("Recovery") || CurrentStream is not {} current) return false;
        var other = _queue.Sources.FirstOrDefault(s => s != current && s.Resolution.Kind == current.Resolution.Kind);
        return other != null && SwitchSource(other, _queue.Sources, CurrentVideo, 1);
    }

    private bool CancelNextEpisode()
    {
        if (_nextEpisode is null) return false;
        _nextEpisode.Cancel();
        _nextEpisode = null;
        _viewModel.Status = "Autoplay cancelled";
        return true;
    }

    private bool StartNextEpisode()
    {
        if (!Experience.On("Autoplay") || _queue is null || _nextEpisode != null || CurrentVideo is not {} id) return false;
        if (InterfacePreferences.NextEpisode(_queue.Episodes,id) is not {} next) return false;
        _ = PlayNextAsync(next);
        return true;
    }

    private async System.Threading.Tasks.Task PlayNextAsync(string id)
    {
        using var pending = new CancellationTokenSource();
        _nextEpisode = pending;
        try
        {
            if (CurrentTitle is not {} title) return;
            for (int n = 10; n > 0; n--)
            {
                ShowPlayerMessage($"Next episode in {n}s  ·  Press B to cancel", false);
                await System.Threading.Tasks.Task.Delay(1000, pending.Token);
            }
            ShowPlayerMessage("Finding next episode  ·  B to cancel", false);
            var client = new StremioAddonClient();
            var options = new System.Collections.Generic.List<StreamItem>();
            pending.CancelAfter(TimeSpan.FromSeconds(20));
            await foreach (var result in StreamQueries.FetchAsync(PrototypeSettings.GetStreamAddons(), id,
                (addon, video, token) => client.GetStreamsAsync(addon, title.Type, video, token),
                TimeSpan.FromSeconds(10), pending.Token))
                options.AddRange(result.Streams.Where(s => s.Resolution.Kind == CurrentStream?.Resolution.Kind));
            pending.Token.ThrowIfCancellationRequested();
            var choices = StreamPlaybackOrder.Order(options).OrderByDescending(Experience.Preferred).ToArray();
            if (choices.Length > 0 && SwitchSource(choices[0], choices, id, 0))
                PrototypeSettings.SaveSelectedEpisode(title.Id, id);
            else ShowPlayerMessage("No matching source for the next episode. Press B for details.", false);
        }
        catch (OperationCanceledException) { if (_nextEpisode == pending) _viewModel.Status = "Next episode timed out"; }
        catch (Exception ex) { DiagnosticsService.Current.Warn("autoplay", ex.GetType().Name); if (_nextEpisode == pending) _viewModel.Status = "Next episode unavailable"; }
        finally { if (_nextEpisode == pending) _nextEpisode = null; }
    }
}