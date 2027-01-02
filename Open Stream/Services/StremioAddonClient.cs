// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;
using Open_Stream.Models;
using Windows.Security.Credentials;
using Windows.Storage;

namespace Open_Stream.Services;
/// <summary>Reads Stremio add-on manifests and requests catalog, metadata, and stream resources.</summary>
/// <remarks>Resource requests are checked against each manifest before a URL is constructed.</remarks>
public sealed class StremioAddonClient
{
    public static readonly Uri CinemetaManifest = new("https://v3-cinemeta.strem.io/manifest.json");
    public static readonly Uri OpenSubtitlesManifest = new("https://opensubtitles-v3.strem.io/manifest.json");
    private static readonly HttpClient DefaultHttp = CreateDefaultHttp();
    private readonly HttpClient _http;

    public StremioAddonClient() : this(DefaultHttp) { }
    internal StremioAddonClient(HttpClient http) => _http = http;
    private static readonly ConcurrentDictionary<string, (AddonManifest Manifest, DateTimeOffset Expires)> ManifestCache = new();
    // Shared across page clients so Home, Discover and Details reuse the same provider responses.
    private static readonly ConcurrentDictionary<string, (object Value, DateTimeOffset Expires)> ResourceCache = new();
    private static readonly ConcurrentDictionary<string, Lazy<Task<object>>> Inflight = new();
    private const int ResourceCacheLimit = 80;

    private static HttpClient CreateDefaultHttp()
    {
        var handler = new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            EnableMultipleHttp2Connections = true,
            MaxConnectionsPerServer = 16
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
    }

    /// <summary>Drop cached catalogue, metadata and stream responses after an explicit refresh.</summary>
    internal static void ClearResourceCache()
    {
        ResourceCache.Clear();
    }

    /// <summary>
    /// Retrieve the provider manifest.
    /// </summary>
    public async Task<AddonManifest> GetManifestAsync(Uri manifestUri, CancellationToken cancellationToken = default)
    {
        // A cache hit must still respect cancellation.
        cancellationToken.ThrowIfCancellationRequested();
        if (ManifestCache.TryGetValue(manifestUri.AbsoluteUri, out var cached) && cached.Expires > DateTimeOffset.UtcNow)
        {
            return cached.Manifest;
        }

        var manifest = await GetAsync(manifestUri, StremioJsonContext.Default.AddonManifest, "manifest", cancellationToken);
        ValidateManifest(manifest, manifestUri);
        ManifestCache[manifestUri.AbsoluteUri] = (manifest, DateTimeOffset.UtcNow.AddMinutes(10));
        return manifest;
    }

    /// <summary>
    /// Request catalog entries from the provider.
    /// </summary>
    public async Task<IReadOnlyList<MetaItem>> GetCatalogAsync(
        string type,
        string catalogId = "top",
        string? search = null,
        CancellationToken cancellationToken = default,
        bool refresh = false)
    {
        var manifest = await GetManifestAsync(CinemetaManifest, cancellationToken);
        if (!SupportsResource(manifest, "catalog", type, catalogId))
            throw new NotSupportedException($"{manifest.Name} does not declare catalog support for {type}/{catalogId}.");

        var catalog = manifest.Catalogs.FirstOrDefault(value => value.Type == type && value.Id == catalogId);
        if (!string.IsNullOrWhiteSpace(search) && catalog?.Extra.Any(value => value.Name == "search") != true)
            throw new NotSupportedException($"{manifest.Name} does not declare search support for {type}/{catalogId}.");

        var extra = string.IsNullOrWhiteSpace(search)
            ? ""
            : "/search=" + Uri.EscapeDataString(search.Trim());
        var uri = BuildResourceUri(CinemetaManifest, $"catalog/{type}/{catalogId}{extra}.json");
        var response = await GetAsync(uri, StremioJsonContext.Default.CatalogResponse, "catalog", cancellationToken, refresh);
        return response.Metas;
    }

    /// <summary>Load a declared catalogue from its installed provider, with optional genre and paging.</summary>
    public async Task<IReadOnlyList<MetaItem>> GetProviderCatalogAsync(
        DiscoverCatalogOption option, string? genre = null, int skip = 0, CancellationToken cancellationToken = default,
        bool refresh = false)
    {
        var manifest = await GetManifestAsync(option.Addon.ManifestUri, cancellationToken);
        var catalog = manifest.Catalogs.FirstOrDefault(c => c.Type == option.Catalog.Type && c.Id == option.Catalog.Id);
        if (catalog is null || !SupportsResource(manifest, "catalog", catalog.Type, catalog.Id))
            throw new NotSupportedException("The provider does not declare this catalogue.");

        // Stremio encodes extras in the resource path, separated by ampersands.
        var extras = new List<string>();
        var genreExtra = catalog.Extra.FirstOrDefault(e => e.Name == "genre");
        if (!string.IsNullOrWhiteSpace(genre))
        {
            if (genreExtra is null || !genreExtra.Options.Contains(genre, StringComparer.OrdinalIgnoreCase))
                throw new ArgumentException("The provider does not declare this genre.");
            extras.Add("genre=" + Uri.EscapeDataString(genre));
        }
        else if (genreExtra?.IsRequired == true)
            throw new ArgumentException("This catalogue requires a genre.");
        if (skip > 0 || catalog.Extra.Any(e => e.Name == "skip" && e.IsRequired))
        {
            if (!catalog.Extra.Any(e => e.Name == "skip")) throw new NotSupportedException("Paging is unavailable.");
            extras.Add("skip=" + Math.Max(0, skip).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        var path = "catalog/" + Uri.EscapeDataString(catalog.Type) + "/" + Uri.EscapeDataString(catalog.Id) +
            (extras.Count == 0 ? "" : "/" + string.Join("&", extras)) + ".json";
        var response = await GetAsync(BuildResourceUri(option.Addon.ManifestUri, path),
            StremioJsonContext.Default.CatalogResponse, "catalog", cancellationToken, refresh);
        return response.Metas ?? Array.Empty<MetaItem>().ToList();
    }

    /// <summary>
    /// Request metadata for the specified media type and identifier.
    /// </summary>
    public async Task<MetaItem?> GetMetaAsync(string type, string id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Try the built-in provider first; a series without videos needs episode metadata from a fallback.
        var primary = await TryGetMetaAsync(CinemetaManifest, type, id, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var series = string.Equals(type, "series", StringComparison.OrdinalIgnoreCase);
        if (primary is not null && (!series || primary.Videos?.Count > 0)) return primary;
        // Do not contact a removed provider while its removal is pending account sync.
        var removed = PrototypeSettings.GetRemovedAddonUrls();
        var providers = PrototypeSettings.GetMetadataAddons().Concat(PrototypeSettings.GetStreamAddons())
            .Select(addon => addon.ManifestUri).Where(uri => uri != CinemetaManifest &&
                !removed.Contains(uri.AbsoluteUri.TrimEnd('/'))).Distinct();
        // Query fallbacks concurrently and prefer a complete response in configured provider order.
        var responses = await Task.WhenAll(providers.Select(uri => TryGetMetaAsync(uri, type, id, cancellationToken)));
        cancellationToken.ThrowIfCancellationRequested();
        return responses.FirstOrDefault(item => item is not null && (!series || item.Videos?.Count > 0))
            ?? primary ?? responses.FirstOrDefault(item => item is not null);
    }
    /// <summary>Returns matching metadata or null when a provider is unsupported or unavailable.</summary>
    /// <remarks>Caller cancellation is propagated; individual provider failures are isolated.</remarks>
    private async Task<MetaItem?> TryGetMetaAsync(Uri provider, string type, string id, CancellationToken cancellationToken)
    {
        try
        {
            var manifest = await GetManifestAsync(provider, cancellationToken);
            // Respect resource types and ID prefixes before requesting metadata.
            if (!SupportsResource(manifest, "meta", type, id)) return null;
            var uri = BuildResourceUri(provider, $"meta/{type}/{Uri.EscapeDataString(id)}.json");
            var item = (await GetAsync(uri, StremioJsonContext.Default.MetaResponse, "meta", cancellationToken)).Meta;
            return item is not null && item.Id == id && item.Type == type ? item : null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            DiagnosticsService.Current.Warn("meta", $"Provider {provider.Host} failed: {exception.GetType().Name}");
            return null;
        }
    }

    /// <summary>
    /// Request stream candidates from the specified provider.
    /// </summary>
    public async Task<IReadOnlyList<StreamItem>> GetStreamsAsync(
        AddonEndpoint addon,
        string type,
        string videoId,
        CancellationToken cancellationToken = default,
        bool refresh = false)
    {
        var manifest = await GetManifestAsync(addon.ManifestUri, cancellationToken);
        if (!SupportsResource(manifest, "stream", type, videoId))
        {
            DiagnosticsService.Current.Info("streams", $"Skipped {manifest.Name}: unsupported {type}/{videoId}");
            return Array.Empty<StreamItem>();
        }

        var uri = BuildResourceUri(addon.ManifestUri,
            $"stream/{type}/{Uri.EscapeDataString(videoId)}.json");
        var response = await GetAsync(uri, StremioJsonContext.Default.StreamResponse, "streams", cancellationToken, refresh);
        foreach (var stream in response.Streams)
        {
            stream.Provider = manifest.Name;
            stream.Resolution = StreamResolver.Resolve(stream);
        }
        return response.Streams;
    }

    /// <summary>Requests external subtitles for the exact movie or episode ID.</summary>
    public async Task<IReadOnlyList<SubtitleItem>> GetSubtitlesAsync(
        AddonEndpoint addon, string type, string videoId, StreamBehaviorHints? hints,
        CancellationToken cancellationToken = default)
    {
        var manifest = await GetManifestAsync(addon.ManifestUri, cancellationToken);
        if (!SupportsResource(manifest, "subtitles", type, videoId))
            return Array.Empty<SubtitleItem>();

        // Only forward actual video hints; never invent a file hash or size.
        var extras = new List<string>();
        if (!string.IsNullOrWhiteSpace(hints?.VideoHash))
            extras.Add("videoHash=" + Uri.EscapeDataString(hints.VideoHash));
        if (hints?.VideoSize is long size && size > 0)
            extras.Add("videoSize=" + size.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (!string.IsNullOrWhiteSpace(hints?.Filename))
            extras.Add("filename=" + Uri.EscapeDataString(hints.Filename));
        var extra = extras.Count == 0 ? "" : "/" + string.Join("&", extras);
        var uri = BuildResourceUri(addon.ManifestUri,
            $"subtitles/{type}/{Uri.EscapeDataString(videoId)}{extra}.json");
        var response = await GetAsync(uri, StremioJsonContext.Default.SubtitleResponse, "subtitles", cancellationToken);
        // A provider can return no exact file match despite having subtitles for the title.
        // Retry once by ID without file-specific hints before reporting an empty result.
        if ((response.Subtitles?.Count ?? 0) == 0 && extra.Length > 0)
        {
            uri = BuildResourceUri(addon.ManifestUri,
                $"subtitles/{type}/{Uri.EscapeDataString(videoId)}.json");
            response = await GetAsync(uri, StremioJsonContext.Default.SubtitleResponse, "subtitles", cancellationToken);
        }
        var results = (response.Subtitles ?? new()).Where(item => item is not null &&
            Uri.TryCreate(item.Url, UriKind.Absolute, out var url) &&
            url.Scheme is "http" or "https").ToList();
        foreach (var item in results) item.Provider = manifest.Name;
        return results;
    }

    /// <summary>Queries installed add-ons independently and yields each completed provider.</summary>
    public async IAsyncEnumerable<IReadOnlyList<SubtitleItem>> GetInstalledSubtitlesAsync(
        IEnumerable<AddonEndpoint> addons, string type, string videoId, StreamBehaviorHints? hints,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Do not let a slow or failed add-on hide tracks from healthy providers.
        var pending = addons.DistinctBy(addon => addon.ManifestUri.AbsoluteUri)
            .Select(async addon =>
            {
                try
                {
                    return await GetSubtitlesAsync(addon, type, videoId, hints, cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception exception)
                {
                    DiagnosticsService.Current.Warn("subtitles", $"Provider {addon.ManifestUri.Host} failed: {exception.GetType().Name}");
                    return Array.Empty<SubtitleItem>();
                }
            }).ToList();
        while (pending.Count > 0)
        {
            var completed = await Task.WhenAny(pending);
            pending.Remove(completed);
            var tracks = await completed;
            cancellationToken.ThrowIfCancellationRequested();
            yield return tracks;
        }
    }

    /// <summary>
    /// Supports resource.
    /// </summary>
    public static bool SupportsResource(AddonManifest manifest, string resource, string type, string id)
    {
        foreach (var descriptor in manifest.Resources)
        {
            string? name = null;
            IReadOnlyList<string> types = manifest.Types;
            IReadOnlyList<string> prefixes = manifest.IdPrefixes;

            if (descriptor.ValueKind == JsonValueKind.String)
            {
                name = descriptor.GetString();
            }
            else if (descriptor.ValueKind == JsonValueKind.Object)
            {
                if (descriptor.TryGetProperty("name", out var nameValue)) name = nameValue.GetString();
                if (descriptor.TryGetProperty("types", out var typeValues) && typeValues.ValueKind == JsonValueKind.Array)
                    types = typeValues.EnumerateArray().Select(value => value.GetString() ?? "").Where(value => value.Length > 0).ToList();
                if (descriptor.TryGetProperty("idPrefixes", out var prefixValues) && prefixValues.ValueKind == JsonValueKind.Array)
                    prefixes = prefixValues.EnumerateArray().Select(value => value.GetString() ?? "").Where(value => value.Length > 0).ToList();
            }

            if (!string.Equals(name, resource, StringComparison.Ordinal)) continue;
            if (types.Count > 0 && !types.Contains(type, StringComparer.Ordinal)) continue;
            if (resource != "catalog" && prefixes.Count > 0 &&
                !prefixes.Any(prefix => id.StartsWith(prefix, StringComparison.Ordinal))) continue;
            if (resource == "catalog" && !manifest.Catalogs.Any(value => value.Type == type && value.Id == id)) continue;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Validate manifest.
    /// </summary>
    private static void ValidateManifest(AddonManifest manifest, Uri uri)
    {
        manifest.Resources ??= new();
        manifest.Types ??= new();
        manifest.IdPrefixes ??= new();
        manifest.Catalogs ??= new();
        // Some providers explicitly return null for optional catalogue fields.
        foreach (var catalog in manifest.Catalogs)
        {
            catalog.Extra ??= new();
            foreach (var extra in catalog.Extra) extra.Options ??= new();
        }

        if (string.IsNullOrWhiteSpace(manifest.Id) ||
            string.IsNullOrWhiteSpace(manifest.Version) ||
            string.IsNullOrWhiteSpace(manifest.Name) ||
            manifest.Resources.Count == 0 ||
            manifest.Types.Count == 0)
        {
            throw new InvalidDataException($"{uri.Host} did not return a valid Stremio add-on manifest.");
        }
    }

    /// <summary>
    /// Build resource uri.
    /// </summary>
    private static Uri BuildResourceUri(Uri manifestUri, string path)
    {
        // Replace only the manifest path, retaining query parameters used by configured add-ons.
        var builder = new UriBuilder(manifestUri);
        var manifestPath = builder.Path;
        var root = manifestPath.EndsWith("manifest.json", StringComparison.OrdinalIgnoreCase)
            ? manifestPath[..^"manifest.json".Length]
            : manifestPath.TrimEnd('/') + "/";
        builder.Path = root + path;
        return builder.Uri;

    }

    private async Task<T> GetAsync<T>(
        Uri uri,
        JsonTypeInfo<T> typeInfo,
        string area,
        CancellationToken cancellationToken,
        bool refresh = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var cacheKey = area + "|" + uri.AbsoluteUri;
        // Manifests keep their own validated cache; do not reuse an unchecked payload.
        if (area != "manifest" && !refresh && TryGetCached(cacheKey, out T cached))
        {
            DiagnosticsService.Current.Info(area, $"Cache hit {uri.Host}");
            return cached;
        }

        // An explicit refresh must not join a request that started before the cache was cleared.
        if (refresh)
            return (T)await FetchAsync(uri, typeInfo, area, cacheKey).WaitAsync(cancellationToken);

        // Share one in-flight GET across pages. Each caller still honours its own cancellation.
        var pending = Inflight.GetOrAdd(cacheKey, _ => new Lazy<Task<object>>(() => FetchAsync(uri, typeInfo, area, cacheKey)));
        try
        {
            var value = await pending.Value.WaitAsync(cancellationToken);
            return (T)value;
        }
        finally
        {
            if (pending.IsValueCreated && pending.Value.IsCompleted)
                Inflight.TryRemove(new KeyValuePair<string, Lazy<Task<object>>>(cacheKey, pending));
        }
    }

    private async Task<object> FetchAsync<T>(Uri uri, JsonTypeInfo<T> typeInfo, string area, string cacheKey)
    {
        var timer = Stopwatch.StartNew();
        // Configured add-ons can embed account tokens in their URL path.
        DiagnosticsService.Current.Info(area, $"GET {uri.Host}");
        try
        {
            // The shared request uses the HTTP timeout, not the first caller's token.
            using var response = await _http.GetAsync(uri);
            response.EnsureSuccessStatusCode();
            await using var stream = await response.Content.ReadAsStreamAsync();
            var value = await JsonSerializer.DeserializeAsync(stream, typeInfo)
                ?? throw new InvalidDataException("The add-on returned an empty response.");
            DiagnosticsService.Current.Info(area, $"{(int)response.StatusCode} in {timer.ElapsedMilliseconds} ms");
            if (area != "manifest") StoreCache(cacheKey, value, CacheLifetime(area));
            return value;
        }
        catch (Exception exception)
        {
            DiagnosticsService.Current.Error(area, $"Failed after {timer.ElapsedMilliseconds} ms: {exception.Message}");
            throw;
        }
    }

    private static TimeSpan CacheLifetime(string area) => area switch
    {
        "meta" => TimeSpan.FromMinutes(20),
        "streams" => TimeSpan.FromMinutes(2),
        "subtitles" => TimeSpan.FromMinutes(2),
        _ => TimeSpan.FromMinutes(5)
    };

    private static bool TryGetCached<T>(string cacheKey, out T value)
    {
        if (ResourceCache.TryGetValue(cacheKey, out var entry) && entry.Expires > DateTimeOffset.UtcNow &&
            entry.Value is T typed)
        {
            value = typed;
            return true;
        }
        value = default!;
        return false;
    }

    private static void StoreCache(string cacheKey, object value, TimeSpan lifetime)
    {
        ResourceCache[cacheKey] = (value, DateTimeOffset.UtcNow.Add(lifetime));
        if (ResourceCache.Count <= ResourceCacheLimit) return;
        var now = DateTimeOffset.UtcNow;
        foreach (var pair in ResourceCache)
        {
            if (pair.Value.Expires <= now) ResourceCache.TryRemove(pair.Key, out _);
        }
        while (ResourceCache.Count > ResourceCacheLimit)
        {
            var oldest = ResourceCache.OrderBy(pair => pair.Value.Expires).FirstOrDefault();
            if (oldest.Key is null) break;
            ResourceCache.TryRemove(oldest.Key, out _);
        }
    }
}
