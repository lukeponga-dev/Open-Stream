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
var escaped = (Uri)method.Invoke(null, [new Uri("https://example.test/config/manifest.json?token=a%2Fb&scope=x%26y"), "meta/series/custom%3A123.json"])!;
Check(escaped.AbsoluteUri == "https://example.test/config/meta/series/custom%3A123.json?token=a%2Fb&scope=x%26y", "Escaped path or query changed");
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
Console.WriteLine("Add-on client regression tests passed");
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
        var body = uri.AbsolutePath.EndsWith("manifest.json") ? manifest : uri.Host == "good.example" ? episodes : empty;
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