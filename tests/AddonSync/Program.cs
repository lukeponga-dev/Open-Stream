// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using Open_Stream.Services;
using System.Text.Json;
static JsonElement Resource(string json) => JsonDocument.Parse(json).RootElement.Clone();
static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
var bad = new Uri("https://bad.example/manifest.json");
var local = new Uri("https://local.example/manifest.json");
var good = new Uri("https://good.example/manifest.json");
PrototypeSettings.Stream = [new("bad", bad), new("local", local)];
var client = new StremioAccountClient
{
    Collection = [
        new() { TransportUrl = bad.AbsoluteUri },
        new() { TransportUrl = good.AbsoluteUri, Manifest = new() { Name = "good", Resources = [Resource("\"stream\""), Resource("{\"name\":\"meta\"}")] } }
    ]
};
var addonClient = new StremioAddonClient { Fetch = (_, _) => throw new HttpRequestException() };
var count = await AccountAddonSync.SyncAsync(client, addonClient, "account", "key", CancellationToken.None);
Check(count == 3, "One failed provider discarded other streams or the local endpoint");
Check(PrototypeSettings.Stream.Any(a => a.ManifestUri == bad), "Failed remote endpoint was not preserved");
Check(PrototypeSettings.Stream.Any(a => a.ManifestUri == local), "Failed local endpoint was not preserved");
Check(PrototypeSettings.Stream.Any(a => a.ManifestUri == good), "Healthy endpoint was not synchronized");
Check(PrototypeSettings.Meta.Any(a => a.ManifestUri == good), "Metadata provider was not saved");
using var cancelled = new CancellationTokenSource();
cancelled.Cancel();
try
{
    await AccountAddonSync.SyncAsync(client, addonClient, "account", "key", cancelled.Token);
    throw new Exception("Cancellation was swallowed");
}
catch (OperationCanceledException) { }
// Simulate the last provider finishing successfully after cancellation was requested.
using var finalCancellation = new CancellationTokenSource();
var originalStreams = PrototypeSettings.Stream;
var originalMeta = PrototypeSettings.Meta;
client.Collection = [new() { TransportUrl = good.AbsoluteUri }];
addonClient.Fetch = (_, _) =>
{
    finalCancellation.Cancel();
    return Task.FromResult(new Open_Stream.Models.TestManifest { Name = "good", Resources = [Resource("\"stream\"")] });
};
PrototypeSettings.Stream = [];
try
{
    await AccountAddonSync.SyncAsync(client, addonClient, "account", "key", finalCancellation.Token);
    throw new Exception("Last provider cancellation was swallowed");
}
catch (OperationCanceledException) { }
Check(PrototypeSettings.Stream.Count == 0 && ReferenceEquals(PrototypeSettings.Meta, originalMeta), "Cancelled sync modified local collections");
PrototypeSettings.Stream = originalStreams;
var subtitle = new Uri("https://subtitles.example/manifest.json");
PrototypeSettings.Stream = [];
client.Collection = [new() { TransportUrl = subtitle.AbsoluteUri,
    Manifest = new() { Name = "subtitles", Resources = [Resource("{\"name\":\"subtitles\"}")] } }];
count = await AccountAddonSync.SyncAsync(client, addonClient, "account", "key", CancellationToken.None);
Check(count == 1 && PrototypeSettings.Stream.Any(a => a.ManifestUri == subtitle), "Subtitle-only provider was discarded during account sync");
// Restricted child profiles download only; local additions cannot be uploaded.
PrototypeSettings.Stream = [new("local", local)];
var writesBefore = client.SetCalls;
count = await AccountAddonSync.SyncAsync(client, addonClient, "restricted-profile", "profile-key",
    CancellationToken.None, allowWrites: false);
Check(client.SetCalls == writesBefore, "Restricted profile performed a remote write");
Check(count == 1 && PrototypeSettings.Stream.All(a => a.ManifestUri == subtitle),
    "Restricted profile merged a locally configured provider");
Console.WriteLine("Account add-on sync and restricted profile regression tests passed");
