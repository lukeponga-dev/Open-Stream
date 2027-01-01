using Open_Stream.Models;
using Open_Stream.Services;

static void Check(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}
var tracker = new PlaybackProgressTracker();
tracker.Sample(0, 0, true);
tracker.Sample(1, 1, true);
tracker.ResetSample();
tracker.Sample(90, 2, true);
tracker.Sample(91, 3, true);
tracker.Sample(91, 4, false);
tracker.Sample(95, 5, true);
tracker.Sample(99, 6, true);
Check(tracker.WatchedSeconds == 2, "Seeks and paused time must not count");
tracker.ResetSample();
tracker.Sample(0, 7, true);
tracker.Sample(1, 8, true);
Check(tracker.WatchedSeconds == 2, "Rewatching the same interval must not count twice");
var restored = new PlaybackProgressTracker(tracker.Ranges);
Check(restored.WatchedSeconds == 2, "Watched ranges must survive restoration");
Check(!PlaybackProgressTracker.IsComplete("movie", 94, 100, false), "Movie threshold");
Check(PlaybackProgressTracker.IsComplete("movie", 95, 100, false), "Movie completion");
Check(PlaybackProgressTracker.IsComplete("series", 90, 100, false), "Episode completion");
Check(PlaybackProgressTracker.IsComplete("movie", 0, 100, true), "Natural end");
var folder = Path.Combine(Environment.CurrentDirectory, ".continue-watching-test-" + Guid.NewGuid());
Directory.CreateDirectory(folder);
try
{
    var path = Path.Combine(folder, "history.json");
    List<WatchProgress> Legacy() => [];
    var item = new MetaItem("series", "series");
    var first = new WatchProgress(item, "episode1", 40, 100, DateTimeOffset.UtcNow);
    var second = new WatchProgress(item, "episode2", 50, 100, DateTimeOffset.UtcNow);
    WatchHistoryStore.Save(path, Legacy, first);
    WatchHistoryStore.Save(path, Legacy, second);
    WatchHistoryStore.Save(path, Legacy, first with { PositionSeconds = 60 });
    var oldSession = WatchHistoryStore.BeginSession(path, item.Type, item.Id, "episode1");
    var newSession = WatchHistoryStore.BeginSession(path, item.Type, item.Id, "episode1");
    WatchHistoryStore.Save(path, Legacy, first with { PositionSeconds = 70 }, newSession);
    WatchHistoryStore.Save(path, Legacy, first with { PositionSeconds = 45 }, oldSession);
    await WatchHistoryStore.FlushAsync();
    var json = await File.ReadAllTextAsync(path);
    var document = System.Text.Json.JsonSerializer.Deserialize(json, StremioJsonContext.Default.WatchHistoryDocument)!;
    Check(document.Version == 1 && document.Items.Count == 2, "Persist episodes independently");
    Check(document.Items.Single(p => p.VideoId == "episode1").PositionSeconds == 70, "Stale sessions must not overwrite newer progress");
}
finally { Directory.Delete(folder, true); }
Console.WriteLine("Continue Watching tests passed");

