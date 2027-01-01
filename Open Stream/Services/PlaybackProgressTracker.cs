using System;
using System.Collections.Generic;
using System.Linq;

namespace Open_Stream.Services;

public sealed record PlaybackRange(double Start, double End);

internal sealed record ContinueWatchingPolicy(double MinimumWatchedSeconds = 30,
    double MovieCompletion = 0.95, double EpisodeCompletion = 0.90, double SaveIntervalSeconds = 15)
{
    public static ContinueWatchingPolicy Current { get; set; } = new();
}

// Samples use a monotonic clock. Discontinuities and non-playing states earn no watch time.
internal sealed class PlaybackProgressTracker
{
    private double? _position;
    private double _clock;
    private readonly List<PlaybackRange> _ranges;
    public IReadOnlyList<PlaybackRange> Ranges => _ranges;
    public double WatchedSeconds => _ranges.Sum(range => range.End - range.Start);

    public PlaybackProgressTracker(IEnumerable<PlaybackRange>? ranges = null)
    {
        _ranges = [];
        if (ranges is null) return;
        foreach (var range in ranges)
            if (double.IsFinite(range.Start) && double.IsFinite(range.End) && range.Start >= 0 && range.End > range.Start)
                AddRange(range.Start, range.End);
    }

    private void AddRange(double start, double end)
    {
        for (var i = _ranges.Count - 1; i >= 0; i--)
        {
            var range = _ranges[i];
            if (range.End < start || range.Start > end) continue;
            start = Math.Min(start, range.Start);
            end = Math.Max(end, range.End);
            _ranges.RemoveAt(i);
        }
        _ranges.Add(new PlaybackRange(start, end));
        _ranges.Sort((a, b) => a.Start.CompareTo(b.Start));
    }

    public void ResetSample() => _position = null;

    public void Sample(double position, double clock, bool playing, double rate = 1)
    {
        if (!playing || !double.IsFinite(position) || !double.IsFinite(clock) || position < 0)
        {
            ResetSample();
            return;
        }
        if (_position is double previous)
        {
            var elapsed = clock - _clock;
            var delta = position - previous;
            var speed = double.IsFinite(rate) && rate > 0 ? rate : 1;
            // A seek or a long gap in sampling starts a new baseline.
            if (elapsed > 0 && elapsed <= 5 && delta > 0 && delta <= elapsed * speed + 0.75)
                AddRange(previous, position);
        }
        _position = position;
        _clock = clock;
    }

    public static bool IsComplete(string type, double watched, double duration, bool ended) =>
        ended || (double.IsFinite(watched) && double.IsFinite(duration) && duration > 0 &&
            watched / duration >= (type == "series" ? ContinueWatchingPolicy.Current.EpisodeCompletion : ContinueWatchingPolicy.Current.MovieCompletion));
}
