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
Console.WriteLine("Account add-on sync regression tests passed");