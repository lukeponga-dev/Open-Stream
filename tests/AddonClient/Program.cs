// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using Open_Stream.Models;
using Open_Stream.Services;
static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
var method = typeof(StremioAddonClient).GetMethod("BuildResourceUri", BindingFlags.NonPublic | BindingFlags.Static)!;
var plain = (Uri)method.Invoke(null, [new Uri("https://example.test/config/manifest.json"), "stream/series/tt123.json"])!;
Check(plain.AbsoluteUri == "https://example.test/config/stream/series/tt123.json", "Plain resource URI changed");
var cachedStream = new StreamItem { Name = "Torrentio\nRD+", Title = "Movie.2026.1080p.WEB" };
Check(cachedStream.IsRdCached && cachedStream.CacheBadge == "RD+" && cachedStream.QualityBadge.Contains("RD+")
    && cachedStream.StreamDetails.StartsWith("RD+"), "Cached Real-Debrid streams must be labelled RD+");
var uncachedStream = new StreamItem { Name = "Torrentio\nRD", Title = "Movie.2026.1080p.WEB" };
Check(!uncachedStream.IsRdCached && uncachedStream.CacheBadge == "" && !uncachedStream.QualityBadge.Contains("RD+"),
    "Uncached Real-Debrid streams must not be labelled RD+");
const string completeHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
const string partialHash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
var serverCache = StreamingServerCache.Parse(
    $$"""
    {
      "{{completeHash}}": { "downloaded": 2000, "files": [ { "length": 2000 } ] },
      "{{partialHash}}": { "downloaded": 524288, "files": [ { "length": 8000000 } ] }
    }
    """);
var downloadedStream = new StreamItem { Name = "Torrentio\n1080p", Title = "Movie.2026.1080p.WEB", InfoHash = completeHash, FileIndex = 0 };
serverCache.Mark(downloadedStream);
Check(downloadedStream.ServerCached && downloadedStream.IsRdCached && downloadedStream.QualityBadge.StartsWith("RD+")
    && downloadedStream.StreamDetails.StartsWith("RD+"), "Fully downloaded server files must be labelled RD+");
var partialStream = new StreamItem { Name = "Torrentio\n1080p", Title = "Movie.2026.1080p.WEB", InfoHash = partialHash, FileIndex = 0 };
serverCache.Mark(partialStream);
Check(!partialStream.ServerCached && !partialStream.IsRdCached && !partialStream.QualityBadge.Contains("RD+"),
    "Partial server probes must not be labelled RD+");
var escaped = (Uri)method.Invoke(null, [new Uri("https://example.test/config/manifest.json?token=a%2Fb&scope=x%26y"), "meta/series/custom%3A123.json"])!;
Check(escaped.AbsoluteUri == "https://example.test/config/meta/series/custom%3A123.json?token=a%2Fb&scope=x%26y", "Escaped path or query changed");
// Browse requests must use the selected provider, genre and paging extras.
var catalogHandler = new FakeHandler();
var catalogClient = new StremioAddonClient(new HttpClient(catalogHandler));
var catalogAddon = new AddonEndpoint("catalog", new Uri("https://catalog.example/config/manifest.json?token=abc"));
var catalogManifest = await catalogClient.GetManifestAsync(catalogAddon.ManifestUri);
var catalogOption = new DiscoverCatalogOption(catalogAddon, catalogManifest.Catalogs.Single(), "catalog");
Check(new DiscoverTypeOption("movie").Label == "Movies" && new DiscoverTypeOption("series").Label == "TV Series",
    "Discover type labels changed");
Check(DiscoverCatalogOption.UsesYears(["2026", "1999"]) && !DiscoverCatalogOption.UsesYears(["2026", "Drama"])
    && !DiscoverCatalogOption.UsesYears([]), "Year filters must contain only four-digit years");
Check(catalogOption.SelectionKey == (catalogOption with { Provider = "Renamed" }).SelectionKey &&
    catalogOption.SelectionKey != (catalogOption with { Addon = new AddonEndpoint("other", new Uri("https://other.example/manifest.json")) }).SelectionKey,
    "Discover preferences should follow the configured provider, not its display name");
var catalogItems = await catalogClient.GetProviderCatalogAsync(catalogOption, "Science Fiction", 100);
Check(catalogItems.Single().Id == "tt456", "Provider catalogue response was not parsed");
Check(catalogHandler.Requests.Any(u => u.AbsolutePath.Contains("catalog/movie/custom/genre=Science%20Fiction&skip=100.json")
    && u.Query == "?token=abc"), "Genre, paging or provider configuration was lost");
var catalogGets = catalogHandler.Requests.Count(u => u.AbsolutePath.Contains("catalog/movie/custom"));
var cachedCatalog = await catalogClient.GetProviderCatalogAsync(catalogOption, "Science Fiction", 100);
Check(cachedCatalog.Single().Id == "tt456", "Cached catalogue response was not reused");
Check(catalogHandler.Requests.Count(u => u.AbsolutePath.Contains("catalog/movie/custom")) == catalogGets,
    "Repeated catalogue request contacted the provider again");
using var cancelledCatalog = new CancellationTokenSource();
cancelledCatalog.Cancel();
try
{
    await catalogClient.GetProviderCatalogAsync(catalogOption, "Science Fiction", 100, cancelledCatalog.Token);
    throw new Exception("Cached catalogue ignored cancellation");
}
catch (OperationCanceledException) { }
var refreshedCatalog = await catalogClient.GetProviderCatalogAsync(catalogOption, "Science Fiction", 100, refresh: true);
Check(refreshedCatalog.Single().Id == "tt456", "Refreshed catalogue response was not parsed");
Check(catalogHandler.Requests.Count(u => u.AbsolutePath.Contains("catalog/movie/custom")) == catalogGets + 1,
    "Explicit catalogue refresh did not contact the provider");
try
{
    await catalogClient.GetProviderCatalogAsync(catalogOption, "Unknown genre");
    throw new Exception("Undeclared genre was accepted");
}
catch (ArgumentException) { }
var handler = new FakeHandler();
var client = new StremioAddonClient(new HttpClient(handler));
PrototypeSettings.Meta = [new("bad", new Uri("https://bad.example/manifest.json")), new("good", new Uri("https://good.example/config/manifest.json?token=abc"))];
var meta = await client.GetMetaAsync("series", "tt123");
Check(meta is not null && meta.Videos.Count == 1, "Healthy provider did not supply episodes after empty Cinemeta and failed provider");
Check(handler.Requests.Any(u => u.AbsoluteUri == "https://good.example/config/meta/series/tt123.json?token=abc"), "Resource path or manifest query was lost");
Check(handler.Requests.Any(u => u.Host == "bad.example"), "Failed provider was not exercised");
// Removed providers must not receive requests even if the previous sync cached them.
PrototypeSettings.Removed.Add("https://good.example/config/manifest.json?token=abc");
var previousRequests = handler.Requests.Count(u => u.Host == "good.example");
var removedMeta = await client.GetMetaAsync("series", "tt123");
Check(removedMeta?.Videos.Count == 0, "Removed provider unexpectedly supplied episodes");
Check(handler.Requests.Count(u => u.Host == "good.example") == previousRequests, "Removed provider was contacted");
using var cancelled = new CancellationTokenSource();
cancelled.Cancel();
try
{
    await client.GetMetaAsync("series", "tt999", cancelled.Token);
    throw new Exception("Cancellation was swallowed");
}
catch (OperationCanceledException) { }
try
{
    await client.GetManifestAsync(StremioAddonClient.CinemetaManifest, cancelled.Token);
    throw new Exception("Cached manifest ignored cancellation");
}
catch (OperationCanceledException) { }
var subtitleAddon = new AddonEndpoint("test", new Uri("https://subtitles.example/config/manifest.json?token=abc"));
var subtitles = await client.GetSubtitlesAsync(subtitleAddon, "series", "tt123:1:2",
    new StreamBehaviorHints { Filename = "Episode 2.mkv", VideoSize = 123 });
Check(subtitles.Count == 1 && subtitles[0].Lang == "eng" && subtitles[0].Provider == "test", "External subtitle response not parsed or invalid URL accepted");
Check(handler.Requests.Any(u => u.AbsolutePath.Contains("subtitles/series/tt123", StringComparison.Ordinal)
    && u.AbsoluteUri.Contains("videoSize=123") && u.AbsoluteUri.Contains("filename=Episode%202.mkv")
    && u.Query == "?token=abc"), "Subtitle request lost episode, video hints or config");
var fallback = await client.GetSubtitlesAsync(subtitleAddon, "series", "tt123:1:3",
    new StreamBehaviorHints { Filename = "unmatched.mkv" });
Check(fallback.Count == 1, "Subtitle lookup did not retry by title ID");
Check(handler.Requests.Any(u => u.AbsolutePath.Contains("tt123%3A1%3A3.json") || u.AbsolutePath.Contains("tt123:1:3.json")), "Unhinted subtitle fallback request missing");
var invalidId = await client.GetSubtitlesAsync(subtitleAddon, "movie", "tt123", null);
Check(invalidId.Count == 0, "Subtitle manifest type restriction ignored");

var srt = SubtitleText.Parse("1\r\n00:00:01,000 --> 00:00:03,000\r\n<i>Hello</i>\r\n\r\n2\r\n00:00:04,000 --> 00:00:05,000\r\nWorld");
Check(srt.Count == 2 && SubtitleText.At(srt, TimeSpan.FromSeconds(2)) == "Hello", "SRT cue parsing failed");
Check(SubtitleText.At(srt, TimeSpan.FromSeconds(3)) == "" && SubtitleText.At(srt, TimeSpan.FromSeconds(4.5)) == "World", "Subtitle seeking or boundaries failed");
var vtt = SubtitleText.Parse("WEBVTT\n\n00:01.000 --> 00:03.000 align:center\nHello &amp; goodbye");
Check(SubtitleText.At(vtt, TimeSpan.FromSeconds(2)) == "Hello & goodbye", "WebVTT cue parsing failed");
var multiProviderResults = new List<SubtitleItem>();
await foreach (var tracks in client.GetInstalledSubtitlesAsync(
    [subtitleAddon, subtitleAddon, new("other", new Uri("https://other-subtitles.example/manifest.json")),
        new("offline", new Uri("https://bad.example/manifest.json"))],
    "series", "tt123:1:2", null))
    multiProviderResults.AddRange(tracks);
Check(multiProviderResults.Count == 2 &&
    multiProviderResults.Any(track => track.Provider == "test") &&
    multiProviderResults.Any(track => track.Provider == "other"), "Installed subtitle providers were not combined or isolated from failure");
Check(multiProviderResults.Select(track => track.Url).Distinct().Count() == 2, "Expected unique tracks from both providers");
// Profile payloads must remain Native AOT compatible and preserve server restrictions.
var master = System.Text.Json.JsonSerializer.Deserialize("""
    {"result":{"_id":"master","email":"example@example.test","premiumPrefs":{"userProfiles":{
      "master":{"name":"Main","hasPin":true,"canManageAddons":true},
      "child":{"name":"Family","hasPin":true,"canManageAddons":false},
      "locked":{"name":"Locked","locked":true}}}}}
    """, StremioJsonContext.Default.StremioUserEnvelope)!.Result!;
var profiles = master.GetProfileChoices();
Check(profiles.Count == 3 && profiles.Any(p => p.Id == "child" && p.HasPin) &&
    profiles.Any(p => p.Id == "locked" && p.Locked), "Profile choices or PIN/lock flags lost");
Check(master.CanManageAddons && master.ProfileName == "Main", "Main profile data not decoded");
var child = System.Text.Json.JsonSerializer.Deserialize("""
    {"result":{"_id":"child","parent_id":"master","premiumPrefs":{"userProfiles":{"child":{"name":"Family","canManageAddons":false}}}}}
    """, StremioJsonContext.Default.StremioUserEnvelope)!.Result!;
Check(!child.CanManageAddons && child.ProfileName == "Family", "Restricted child permissions not enforced");
Check(new StremioUser { Id = "child", ParentId = "master" }.CanManageAddons == false, "Missing child permissions must deny writes");
Check(new StremioUser { Id = "legacy" }.GetProfileChoices().Single().Id == "legacy", "Legacy account lost main profile");
var auth = System.Text.Json.JsonSerializer.Serialize(new StremioProfileAuthRequest
    { AuthKey = "fake", ProfileId = "child", Pin = "1234" }, StremioJsonContext.Default.StremioProfileAuthRequest);
using var authJson = System.Text.Json.JsonDocument.Parse(auth);
Check(authJson.RootElement.GetProperty("profileId").GetString() == "child" &&
    authJson.RootElement.GetProperty("pin").GetString() == "1234" &&
    authJson.RootElement.GetProperty("authKey").GetString() == "fake", "Profile authentication payload changed");
Console.WriteLine("Add-on client, subtitle and profile payload regression tests passed");
// Stremio resume imports keep millisecond conversion, episode identity and completion semantics.
var remoteWatchedAt = DateTimeOffset.Parse("2026-12-20T10:00:00Z");
var resumeItem = new StremioLibraryItem
{
    Id = "tt123", Name = "Fixture series", Type = "series", Temp = true, Removed = true,
    ModifiedAt = remoteWatchedAt.AddDays(1),
    State = new StremioLibraryItemState
    {
        VideoId = "tt123:1:2", TimeOffset = 120000, Duration = 2400000,
        LastWatched = System.Text.Json.JsonSerializer.SerializeToElement(remoteWatchedAt)
    }
};
var importedResume = WatchHistoryMerge.FromRemote(resumeItem)!;
Check(importedResume.PositionSeconds == 120 && importedResume.DurationSeconds == 2400 &&
    importedResume.VideoId == "tt123:1:2" && importedResume.UpdatedAt == remoteWatchedAt,
    "Imported resume must preserve episode ID, convert milliseconds and use playback time");
Check(WatchHistoryMerge.IsResumable(importedResume), "Valid remote resume must appear on Home");
var completedResume = importedResume with { PositionSeconds = 0, UpdatedAt = remoteWatchedAt.AddMinutes(1) };
Check(!WatchHistoryMerge.IsResumable(WatchHistoryMerge.Merge([completedResume], [importedResume]).Single()),
    "A newer local completion must suppress stale server progress");
var remoteRestart = importedResume with { UpdatedAt = remoteWatchedAt.AddMinutes(2) };
Check(WatchHistoryMerge.IsResumable(WatchHistoryMerge.Merge([completedResume], [remoteRestart]).Single()),
    "A fresh remote playback must replace an older local completion");
var localNewer = importedResume with { PositionSeconds = 400, UpdatedAt = remoteWatchedAt.AddMinutes(3) };
Check(WatchHistoryMerge.Merge([localNewer], [remoteRestart]).Single().PositionSeconds == 400,
    "Newer local resume must survive synchronization");
resumeItem.State.VideoId = null;
Check(WatchHistoryMerge.FromRemote(resumeItem) is null, "Series resume must never guess an episode");
resumeItem.Type = "movie";
Check(WatchHistoryMerge.FromRemote(resumeItem)?.VideoId == resumeItem.Id, "Movie can use its title ID");
resumeItem.Temp = false;
Check(WatchHistoryMerge.FromRemote(resumeItem) is null, "Removed non-temporary records must not be imported");
resumeItem.Removed = false;
resumeItem.State.TimeOffset = 2500000;
Check(WatchHistoryMerge.FromRemote(resumeItem) is null, "Invalid offset must not enter resume cache");
Console.WriteLine("Stremio resume history merge regression tests passed");
// Prepared torrent URLs must not be reused across episodes or tracker sets.
var cacheRoot = new Uri("https://server.example/");
var episodeOneKey = PreparedTorrentCacheKey.Build(cacheRoot, "abc", -1, "S01E01", ["tracker:udp://a.example"]);
var episodeTwoKey = PreparedTorrentCacheKey.Build(cacheRoot, "abc", -1, "S01E02", ["tracker:udp://a.example"]);
Check(episodeOneKey != episodeTwoKey, "Episodes distinguished only by fileMustInclude must not share a prepared URL");
Check(episodeOneKey != PreparedTorrentCacheKey.Build(cacheRoot, "abc", -1, "S01E01", ["tracker:udp://b.example"]),
    "Different tracker overrides must not share a prepared URL");
Check(episodeOneKey == PreparedTorrentCacheKey.Build(cacheRoot, "abc", -1, " S01E01 ",
        ["tracker:udp://a.example", "tracker:udp://a.example"]),
    "Equivalent inputs (trimmed filter, duplicate sources) must share a prepared URL");
Console.WriteLine("Prepared torrent cache key regression tests passed");
// Require-HTTPS setting: internet servers need HTTPS, LAN servers may use HTTP.
Check(!RemoteHttpsPolicy.IsAllowed(new Uri("http://server.example.com:11470/"), true),
    "Remote HTTP server must be rejected when HTTPS is required");
Check(RemoteHttpsPolicy.IsAllowed(new Uri("https://server.example.com/"), true),
    "Remote HTTPS server must be allowed");
Check(RemoteHttpsPolicy.IsAllowed(new Uri("http://192.168.1.20:11470/"), true),
    "LAN HTTP server must be allowed");
Check(RemoteHttpsPolicy.IsAllowed(new Uri("http://127.0.0.1:11470/"), true),
    "Loopback HTTP server must be allowed");
Check(RemoteHttpsPolicy.IsAllowed(new Uri("http://server.example.com:11470/"), false),
    "Remote HTTP server must be allowed when the setting is disabled");
Console.WriteLine("Remote HTTPS policy regression tests passed");



sealed class FakeHandler : HttpMessageHandler
{
    public ConcurrentQueue<Uri> Requests { get; } = new();
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var uri = request.RequestUri!;
        Requests.Enqueue(uri);
        if (uri.Host == "bad.example") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        const string manifest = """{"id":"test","version":"1.0.0","name":"test","resources":["meta"],"types":["series"],"idPrefixes":["tt"]}""";
        const string empty = """{"meta":{"id":"tt123","type":"series","name":"empty","videos":[]}}""";
        const string episodes = """{"meta":{"id":"tt123","type":"series","name":"good","videos":[{"id":"tt123:1:1","season":1,"episode":1}]}}""";
        const string subtitleManifest = """{"id":"test","version":"1.0.0","name":"test","resources":[{"name":"subtitles","types":["series"],"idPrefixes":["tt"]}],"types":["series"]}""";
        const string subtitleResponse = """{"subtitles":[{"id":"1","url":"https://example.test/test.srt","lang":"eng"},{"id":"2","url":"file:///bad","lang":"eng"}]}""";
        const string catalogManifest = """{"id":"catalog-test","version":"1.0.0","name":"catalog","resources":["catalog"],"types":["movie"],"catalogs":[{"type":"movie","id":"custom","name":"Custom","extra":[{"name":"genre","options":["Science Fiction"]},{"name":"skip"}]}]}""";
        const string catalogResponse = """{"metas":[{"id":"tt456","type":"movie","name":"Test"}]}""";
        var body = uri.Host == "catalog.example" ? (uri.AbsolutePath.EndsWith("manifest.json") ? catalogManifest : catalogResponse)
            : uri.Host == "other-subtitles.example"
            ? (uri.AbsolutePath.EndsWith("manifest.json") ? subtitleManifest.Replace("\"name\":\"test\"", "\"name\":\"other\"") :
                subtitleResponse.Replace("https://example.test/test.srt", "https://example.test/other.srt"))
            : uri.Host == "subtitles.example"
            ? (uri.AbsolutePath.EndsWith("manifest.json") ? subtitleManifest :
                uri.AbsolutePath.Contains("filename=unmatched.mkv") ? """{"subtitles":[]}""" : subtitleResponse)
            : uri.AbsolutePath.EndsWith("manifest.json") ? manifest : uri.Host == "good.example" ? episodes : empty;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    }
}
namespace Windows.Security.Credentials { }
namespace Windows.Storage { }
namespace Open_Stream.Services
{
    public static class StreamResolver { public static StreamResolution Resolve(StreamItem stream) => StreamResolution.Unsupported("test"); }
    public static class PrototypeSettings
    {
        public static HashSet<string> Removed = new(StringComparer.OrdinalIgnoreCase);
        public static HashSet<string> GetRemovedAddonUrls() => Removed;
        public static List<AddonEndpoint> Meta = [];
        public static List<AddonEndpoint> GetMetadataAddons() => Meta;
        public static List<AddonEndpoint> GetStreamAddons() => [];
    }
    public sealed class DiagnosticsService
    {
        public static DiagnosticsService Current { get; } = new();
        public void Warn(string area, string message) { }
        public void Error(string area, string message) { }
        public void Info(string area, string message) { }
    }
}
