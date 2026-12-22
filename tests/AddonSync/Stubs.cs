// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Text.Json;
using Open_Stream.Models;
namespace Open_Stream.Models
{
    public sealed record AddonEndpoint(string Name, Uri ManifestUri);
    public sealed class TestManifest
    {
        public string Name { get; set; } = "";
        public List<JsonElement> Resources { get; set; } = [];
    }
    public sealed class StremioAddonDescriptor
    {
        public string TransportUrl { get; set; } = "";
        public TestManifest? Manifest { get; set; }
    }
}
namespace Open_Stream.Services
{
    public static class PrototypeSettings
    {
        public static List<AddonEndpoint> Stream = [];
        public static List<AddonEndpoint> Meta = [];
        public static HashSet<string> GetRemovedAddonUrls(string id) => new(StringComparer.OrdinalIgnoreCase);
        public static List<AddonEndpoint> GetStreamAddons(string id) => Stream;
        public static List<AddonEndpoint> GetMetadataAddons(string id) => Meta;
        public static void SetStreamAddons(List<AddonEndpoint> items, string id) => Stream = items;
        public static void SetMetadataAddons(List<AddonEndpoint> items, string id) => Meta = items;
        public static void ClearRemovedAddons(string id) { }
    }
    public sealed class StremioAccountClient
    {
        public List<StremioAddonDescriptor> Collection = [];
        public Task<List<StremioAddonDescriptor>> GetAddonCollectionAsync(string key, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(Collection);
        }
        public int SetCalls { get; private set; }
        public Task SetAddonCollectionAsync(string key, List<StremioAddonDescriptor> items, CancellationToken ct)
        {
            SetCalls++;
            return Task.CompletedTask;
        }
    }
    public sealed class StremioAddonClient
    {
        public Func<Uri, CancellationToken, Task<TestManifest>> Fetch = (_, _) => throw new NotImplementedException();
        public Task<TestManifest> GetManifestAsync(Uri uri, CancellationToken ct) => Fetch(uri, ct);
    }
    public sealed class DiagnosticsService
    {
        public static DiagnosticsService Current { get; } = new();
        public void Warn(string category, string message) { }
    }
}