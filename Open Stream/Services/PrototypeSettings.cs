// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Text.Json;
using Open_Stream.Models;
using System;
using System.IO;
using System.Threading.Tasks;
using Windows.ApplicationModel.Activation;
using Windows.Storage;
using Windows.System.Profile;
using Windows.UI.ViewManagement;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using System.Collections.Generic;
using System.Linq;
namespace Open_Stream.Services;

public static class PrototypeSettings
{
    public const string DefaultStreamingServiceUrl = "https://stremio.tail2b8f8b.ts.net/";
    private const string UseDeviceKey = "UseDeviceTorrentEngine";
    private const string StreamAddonsKey = "StreamAddons";
    private const string LibraryKey = "Library";
    public static string? ActiveAccountId { get; set; }

    public static string? DiscoverSelection
    {
        get => ApplicationData.Current.LocalSettings.Values[AccountKey("DiscoverSelection", null)] as string;
        set => ApplicationData.Current.LocalSettings.Values[AccountKey("DiscoverSelection", null)] = value ?? "";
    }
    // Interface preferences are private to the active profile on this device.
    public static string GetInterfaceTheme() =>
        InterfacePreferences.NormalizeTheme(ApplicationData.Current.LocalSettings.Values[AccountKey("InterfaceTheme", null)] as string);

    public static void SetInterfaceTheme(string theme) =>
        ApplicationData.Current.LocalSettings.Values[AccountKey("InterfaceTheme", null)] = InterfacePreferences.NormalizeTheme(theme);

    public static int GetInterfaceZoom() =>
        InterfacePreferences.NormalizeZoom(ApplicationData.Current.LocalSettings.Values[AccountKey("InterfaceZoom", null)] as int? ?? 100);

    public static void SetInterfaceZoom(int percent) =>
        ApplicationData.Current.LocalSettings.Values[AccountKey("InterfaceZoom", null)] = InterfacePreferences.NormalizeZoom(percent);

    public static bool GetSpotlightEnabled() =>
        ApplicationData.Current.LocalSettings.Values[AccountKey("SpotlightEnabled", null)] as bool? ?? true;

    public static void SetSpotlightEnabled(bool enabled) =>
        ApplicationData.Current.LocalSettings.Values[AccountKey("SpotlightEnabled", null)] = enabled;

    // Null means automatically include every installed catalogue; an empty set means none.
    public static HashSet<string>? GetSpotlightCatalogs()
    {
        var raw = ReadAccountText(AccountKey("SpotlightCatalogs", null));
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            return JsonSerializer.Deserialize(raw, StremioJsonContext.Default.ListString)?
                .ToHashSet(StringComparer.Ordinal);
        }
        catch (JsonException) { return null; }
    }

    public static void SetSpotlightCatalogs(IEnumerable<string>? keys)
    {
        var key = AccountKey("SpotlightCatalogs", null);
        if (keys is null) RemoveAccountText(key);
        else WriteAccountText(key, JsonSerializer.Serialize(keys.Distinct(StringComparer.Ordinal).ToList(), StremioJsonContext.Default.ListString));
    }

    private const string RemovedAddonUrlsKey = "RemovedAddonUrls";
    private const string StreamingServiceUrlKey = "StreamingServiceUrl";
    private const string PosterAnimationsKey = "PosterAnimations";
    private const string StreamingCacheKey = "StreamingCache";
    private const string RemoteHttpsKey = "RemoteHttps";
    private const string TorrentProfileKey = "TorrentProfile";

    /// <summary>
    /// Get selected episode.
    /// </summary>
    public static string? GetSelectedEpisode(string seriesId) =>
        ApplicationData.Current.LocalSettings.Values[AccountKey("Episode:" + seriesId, null)] as string;

    /// <summary>
    /// Save selected episode.
    /// </summary>
    public static void SaveSelectedEpisode(string seriesId, string videoId) =>
        ApplicationData.Current.LocalSettings.Values[AccountKey("Episode:" + seriesId, null)] = videoId;

    /// <summary>
    /// Get streaming cache.
    /// </summary>
    public static string GetStreamingCache() =>
        ApplicationData.Current.LocalSettings.Values[StreamingCacheKey] as string ?? "2GB";

    /// <summary>
    /// Set streaming cache.
    /// </summary>
    public static void SetStreamingCache(string value) =>
        ApplicationData.Current.LocalSettings.Values[StreamingCacheKey] = value;

    /// <summary>
    /// Get streaming cache limit in bytes. Device caps may lower this further.
    /// </summary>
    public static long GetStreamingCacheBytes() => GetStreamingCache() switch
    {
        "512MB" => 512L * 1024 * 1024,
        "1GB" => 1024L * 1024 * 1024,
        "4GB" => 4L * 1024 * 1024 * 1024,
        _ => 2L * 1024 * 1024 * 1024
    };

    /// <summary>
    /// Get remote https mode.
    /// </summary>
    public static string GetRemoteHttpsMode() =>
        ApplicationData.Current.LocalSettings.Values[RemoteHttpsKey] as string ?? "Disabled";

    /// <summary>
    /// Set remote https mode.
    /// </summary>
    public static void SetRemoteHttpsMode(string value) =>
        ApplicationData.Current.LocalSettings.Values[RemoteHttpsKey] = value;

    /// <summary>
    /// Get torrent profile.
    /// </summary>
    public static string GetTorrentProfile() =>
        ApplicationData.Current.LocalSettings.Values[TorrentProfileKey] as string ?? "Default";

    /// <summary>
    /// Set torrent profile.
    /// </summary>
    public static void SetTorrentProfile(string value) =>
        ApplicationData.Current.LocalSettings.Values[TorrentProfileKey] = value;

    /// <summary>
    /// Get poster animations enabled.
    /// </summary>
    public static bool GetPosterAnimationsEnabled() =>
        ApplicationData.Current.LocalSettings.Values[PosterAnimationsKey] as bool? ?? true;

    /// <summary>
    /// Set poster animations enabled.
    /// </summary>
    public static void SetPosterAnimationsEnabled(bool enabled) =>
        ApplicationData.Current.LocalSettings.Values[PosterAnimationsKey] = enabled;
    // LocalSettings values are size-limited; keep unbounded account data in the app's private LocalFolder.
    // Credentials remain in PasswordVault and are never passed to this file store.
    private static string? ReadAccountText(string key) =>
        AccountTextStorage.Read(ApplicationData.Current.LocalFolder.Path, key,
            () => ApplicationData.Current.LocalSettings.Values[key] as string,
            () => ApplicationData.Current.LocalSettings.Values.Remove(key));

    private static void WriteAccountText(string key, string value) =>
        AccountTextStorage.Write(ApplicationData.Current.LocalFolder.Path, key, value,
            () => ApplicationData.Current.LocalSettings.Values.Remove(key));

    private static void RemoveAccountText(string key) =>
        AccountTextStorage.Remove(ApplicationData.Current.LocalFolder.Path, key,
            () => ApplicationData.Current.LocalSettings.Values.Remove(key));

    private const string ProfileEmailKey = "ProfileEmail";
    private const string ProfileIdKey = "ProfileId";
    private const string ProfileAvatarKey = "ProfileAvatar";
    private const string ProfileAddonCountKey = "ProfileAddonCount";

    /// <summary>
    /// Get profile cache.
    /// </summary>
    public static AccountProfileCache? GetProfileCache()
    {
        var email = ApplicationData.Current.LocalSettings.Values[ProfileEmailKey] as string;
        if (string.IsNullOrWhiteSpace(email)) return null;
        var id = ApplicationData.Current.LocalSettings.Values[ProfileIdKey] as string ?? "";
        var avatar = ReadAccountText(ProfileAvatarKey);
        var count = ApplicationData.Current.LocalSettings.Values[ProfileAddonCountKey] as int? ?? 0;
        return new AccountProfileCache(email, id, avatar, count);
    }

    /// <summary>
    /// Save profile cache.
    /// </summary>
    public static void SaveProfileCache(AccountProfileCache profile)
    {
        ApplicationData.Current.LocalSettings.Values[ProfileEmailKey] = profile.Email;
        ApplicationData.Current.LocalSettings.Values[ProfileIdKey] = profile.Id;
        WriteAccountText(ProfileAvatarKey, profile.Avatar ?? "");
        ApplicationData.Current.LocalSettings.Values[ProfileAddonCountKey] = profile.AddonCount;
    }

    /// <summary>
    /// Clear profile cache.
    /// </summary>
    public static void ClearProfileCache()
    {
        foreach (var key in new[] { ProfileEmailKey, ProfileIdKey, ProfileAddonCountKey })
            ApplicationData.Current.LocalSettings.Values.Remove(key);
        RemoveAccountText(ProfileAvatarKey);
    }

    /// <summary>
    /// Account prefix.
    /// </summary>
    private static string AccountPrefix(string? accountId) =>
        accountId is null ? "" : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(accountId))) + "-";

    /// <summary>
    /// Account key.
    /// </summary>
    internal static string PreferenceKey(string key) => AccountKey(key, null);
    private static string AccountKey(string key, string? accountId) =>
        AccountPrefix(accountId ?? ActiveAccountId) + key;

    /// <summary>
    /// Get stream addons.
    /// </summary>
    public static IReadOnlyList<AddonEndpoint> GetStreamAddons(string? accountId = null)
    {
        var raw = ReadAccountText(AccountKey(StreamAddonsKey, accountId));
        return ParseStreamAddons(raw);
    }

    /// <summary>
    /// Parse stream addons.
    /// </summary>
    public static IReadOnlyList<AddonEndpoint> ParseStreamAddons(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return Array.Empty<AddonEndpoint>();

        return raw.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.Trim())
            .Where(line => Uri.TryCreate(line, UriKind.Absolute, out var uri) &&
                           uri.Scheme == Uri.UriSchemeHttps)
            .Select((line, index) => new AddonEndpoint($"Configured add-on {index + 1}", new Uri(line)))
            .ToList();
    }

    /// <summary>
    /// Get stream addon text.
    /// </summary>
    public static string GetStreamAddonText(string? accountId = null) =>
        ReadAccountText(AccountKey(StreamAddonsKey, accountId)) ?? "";

    /// <summary>
    /// Set stream addon text.
    /// </summary>
    public static void SetStreamAddonText(string value, string? accountId = null) =>
        WriteAccountText(AccountKey(StreamAddonsKey, accountId), value.Trim());

    /// <summary>
    /// Set stream addons.
    /// </summary>
    public static void SetStreamAddons(IEnumerable<AddonEndpoint> addons, string? accountId = null) =>
        SetStreamAddonText(string.Join(Environment.NewLine, addons.Select(addon => addon.ManifestUri.AbsoluteUri)), accountId);

    /// <summary>Get synchronized add-on endpoints for metadata fallback.</summary>
    public static IReadOnlyList<AddonEndpoint> GetMetadataAddons(string? accountId = null) =>
        ParseStreamAddons(ReadAccountText(AccountKey("metadataAddons", accountId)));

    /// <summary>Save synchronized add-on endpoints for metadata fallback.</summary>
    public static void SetMetadataAddons(IEnumerable<AddonEndpoint> addons, string? accountId = null) =>
        WriteAccountText(AccountKey("metadataAddons", accountId),
            string.Join(Environment.NewLine, addons.Select(addon => addon.ManifestUri.AbsoluteUri)));
    /// <summary>
    /// Get removed addon urls.
    /// </summary>
    public static HashSet<string> GetRemovedAddonUrls(string? accountId = null)
    {
        var raw = ReadAccountText(AccountKey(RemovedAddonUrlsKey, accountId));
        if (string.IsNullOrWhiteSpace(raw)) return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            return (JsonSerializer.Deserialize(raw, StremioJsonContext.Default.ListString) ?? new List<string>())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch { return new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
    }

    /// <summary>
    /// Mark addon removed.
    /// </summary>
    public static void MarkAddonRemoved(string url, string? accountId = null)
    {
        var removed = GetRemovedAddonUrls(accountId);
        removed.Add(url.TrimEnd('/'));
        WriteAccountText(AccountKey(RemovedAddonUrlsKey, accountId),
            JsonSerializer.Serialize(removed.ToList(), StremioJsonContext.Default.ListString));
    }

    /// <summary>
    /// Clear removed addon.
    /// </summary>
    public static void ClearRemovedAddon(string url, string? accountId = null)
    {
        var removed = GetRemovedAddonUrls(accountId);
        removed.Remove(url.TrimEnd('/'));
        WriteAccountText(AccountKey(RemovedAddonUrlsKey, accountId),
            JsonSerializer.Serialize(removed.ToList(), StremioJsonContext.Default.ListString));
    }

    /// <summary>
    /// Clear removed addons.
    /// </summary>
    public static void ClearRemovedAddons(string accountId) =>
        RemoveAccountText(AccountKey(RemovedAddonUrlsKey, accountId));

    /// <summary>
    /// Get streaming service url text.
    /// </summary>
    public static string GetStreamingServiceUrlText()
    {
        var saved = ApplicationData.Current.LocalSettings.Values[StreamingServiceUrlKey] as string;
        if (saved is null) return DefaultStreamingServiceUrl;
        if (ApplicationData.Current.LocalSettings.Values[UseDeviceKey] is false) return saved;

        // Migrate previous defaults while preserving custom servers and an explicit disconnect.
        var normalized = saved.Trim().TrimEnd('/') + "/";
        if (string.Equals(normalized, "https://stremio-server.tail2b8f8b.ts.net/", StringComparison.OrdinalIgnoreCase))
          
        {
            return DefaultStreamingServiceUrl;
        }

        return saved;
    }

    /// <summary>
    /// Get streaming service url.
    /// </summary>
    public static Uri? GetStreamingServiceUrl()
    {
        var local = ApplicationData.Current.LocalSettings.Values[UseDeviceKey] as bool? ?? false;
        if (local) return null;
        var value = GetStreamingServiceUrlText().Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)) return null;
        return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
    }

    /// <summary>
    /// Set streaming service url.
    /// </summary>
    public static void SetStreamingServiceUrl(Uri uri)
    {
        var settings = ApplicationData.Current.LocalSettings.Values;
        settings[StreamingServiceUrlKey] = uri.AbsoluteUri.TrimEnd('/') + "/";
        settings[UseDeviceKey] = false;
    }

    public static void UseDeviceTorrentEngine() =>
        ApplicationData.Current.LocalSettings.Values[UseDeviceKey] = true;

    /// <summary>
    /// Clear streaming service url.
    /// </summary>
    public static void ClearStreamingServiceUrl() =>
        ApplicationData.Current.LocalSettings.Values[StreamingServiceUrlKey] = "";

    /// <summary>
    /// Library file path.
    /// </summary>
    private static string LibraryFilePath(string fileName) =>
        System.IO.Path.Combine(ApplicationData.Current.LocalFolder.Path, fileName);

    /// <summary>
    /// Read library file.
    /// </summary>
    private static IReadOnlyList<MetaItem> ReadLibraryFile(string fileName, string legacyKey)
    {
        try
        {
            var path = LibraryFilePath(fileName);
            if (System.IO.File.Exists(path))
                return JsonSerializer.Deserialize(System.IO.File.ReadAllText(path), StremioJsonContext.Default.ListMetaItem)
                    ?? new List<MetaItem>();

            // Migrate older builds' LocalSettings values once. Large libraries are
            // stored in LocalFolder files from this build onward (LocalSettings has a small value limit).
            var legacy = ApplicationData.Current.LocalSettings.Values[legacyKey] as string;
            if (string.IsNullOrWhiteSpace(legacy)) return Array.Empty<MetaItem>();
            var migrated = JsonSerializer.Deserialize(legacy, StremioJsonContext.Default.ListMetaItem)
                ?? new List<MetaItem>();
            WriteLibraryFile(fileName, migrated);
            ApplicationData.Current.LocalSettings.Values.Remove(legacyKey);
            return migrated;
        }
        catch (Exception exception)
        {
            DiagnosticsService.Current.Warn("library", $"Could not read {fileName}: {exception.Message}");
            return Array.Empty<MetaItem>();
        }
    }

    /// <summary>
    /// Write library file.
    /// </summary>
    private static void WriteLibraryFile(string fileName, IEnumerable<MetaItem> items)
    {
        var path = LibraryFilePath(fileName);
        var json = JsonSerializer.Serialize(items, StremioJsonContext.Default.ListMetaItem);
        WriteAtomically(path, json);
    }

    /// <summary>
    /// Persist JSON using an atomic file replacement strategy.
    /// </summary>
    private static void WriteAtomically(string path, string json)
    {
        var temporaryPath = path + ".tmp";
        System.IO.File.WriteAllText(temporaryPath, json);
        System.IO.File.Move(temporaryPath, path, overwrite: true);
    }

    /// <summary>
    /// Read account library.
    /// </summary>
    internal static AccountLibrary ReadAccountLibrary(string accountId)
    {
        var path = LibraryFilePath(AccountPrefix(accountId) + "library.json");
        return System.IO.File.Exists(path)
            ? JsonSerializer.Deserialize(System.IO.File.ReadAllText(path), StremioJsonContext.Default.AccountLibrary)
                ?? new AccountLibrary()
            : new AccountLibrary();
    }

    /// <summary>
    /// Save account library.
    /// </summary>
    internal static void SaveAccountLibrary(string accountId, AccountLibrary library)
    {
        var path = LibraryFilePath(AccountPrefix(accountId) + "library.json");
        WriteAtomically(path, JsonSerializer.Serialize(library, StremioJsonContext.Default.AccountLibrary));
    }

    /// <summary>
    /// Get library.
    /// </summary>
    public static IReadOnlyList<MetaItem> GetLibrary()
    {
        if (ActiveAccountId is not { } accountId)
            return ReadLibraryFile("library.json", LibraryKey);

        var library = ReadAccountLibrary(accountId);
        var editedIds = library.Pending.Select(edit => edit.Item.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return library.Pending.Where(edit => !edit.Removed).Select(edit => edit.Item)
            .Concat(library.Items.Where(item => !editedIds.Contains(item.Id))).ToList();
    }
    /// <summary>
    /// Is in library.
    /// </summary>
    public static bool IsInLibrary(string id) => GetLibrary().Any(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));

    private static ApplicationDataContainer WatchHistory =>
        // Keep legacy device history for signed-out use; never merge it into a new profile.
        ApplicationData.Current.LocalSettings.CreateContainer(AccountKey("WatchHistory", ActiveAccountId), ApplicationDataCreateDisposition.Always);

    private static List<(string Key, WatchProgress Progress)> ReadLocalWatchHistory()
    {
        var history = new List<(string, WatchProgress)>();
        foreach (var entry in WatchHistory.Values)
        {
            if (entry.Value is not string value) continue;
            try
            {
                var progress = JsonSerializer.Deserialize(value, StremioJsonContext.Default.WatchProgress);
                if (progress?.Item is not null && !string.IsNullOrWhiteSpace(progress.Item.Id) &&
                    !string.IsNullOrWhiteSpace(progress.VideoId) && double.IsFinite(progress.PositionSeconds) &&
                    double.IsFinite(progress.DurationSeconds))
                    history.Add((entry.Key, progress));
            }
            catch (JsonException) { }
        }
        return history;
    }

    // Keep the server snapshot separate from local playback so stale remote positions
    // cannot overwrite newer progress, including locally completed titles.
    internal static void SaveSyncedWatchHistory(string accountId, IEnumerable<StremioLibraryItem> items)
    {
        try
        {
            var snapshot = WatchHistoryMerge.Merge(Array.Empty<WatchProgress>(),
                items.Select(WatchHistoryMerge.FromRemote).OfType<WatchProgress>()).Take(100).ToList();
            WriteAtomically(LibraryFilePath(AccountPrefix(accountId) + "resume.json"),
                JsonSerializer.Serialize(snapshot, StremioJsonContext.Default.ListWatchProgress));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            DiagnosticsService.Current.Warn("watch-history", "Could not cache synchronized resume positions.");
        }
    }

    private static string LocalHistoryPath() => LibraryFilePath(AccountPrefix(ActiveAccountId) + "continue_watching.json");

    private static List<WatchProgress> ReadLegacyHistory() =>
        ReadLocalWatchHistory().Select(entry => entry.Progress).ToList();

    private static IReadOnlyList<WatchProgress> GetMergedWatchHistory()
    {
        var local = WatchHistoryStore.Read(LocalHistoryPath(), ReadLegacyHistory);
        var remote = new List<WatchProgress>();
        if (ActiveAccountId is { } accountId)
        {
            try
            {
                var path = LibraryFilePath(AccountPrefix(accountId) + "resume.json");
                if (File.Exists(path))
                    remote = JsonSerializer.Deserialize(File.ReadAllText(path), StremioJsonContext.Default.ListWatchProgress) ?? [];
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                DiagnosticsService.Current.Warn("watch-history", "Could not read synchronized resume positions.");
            }
        }
        return WatchHistoryMerge.Merge(local, remote);
    }

    /// <summary>Display the newest unfinished titles from this device and the active Stremio profile.</summary>
    internal static IReadOnlyList<WatchProgress> LibraryHistory() => GetMergedWatchHistory();

    internal static IReadOnlyList<WatchProgress> RecentTitles() => GetMergedWatchHistory().OrderByDescending(p => p.UpdatedAt).Take(24).ToList();
    public static IReadOnlyList<WatchProgress> GetWatchHistory() =>
        GetMergedWatchHistory().Where(WatchHistoryMerge.IsResumable).Take(12).ToList();

    internal static WatchProgress? GetTitleWatchProgress(string type, string id) =>
        GetMergedWatchHistory().FirstOrDefault(progress => WatchHistoryMerge.IsResumable(progress) &&
            progress.Item.Type == type && progress.Item.Id == id);

    /// <summary>Resolve resume position even when the title is outside the visible Home shelf.</summary>
    public static WatchProgress? GetWatchProgress(string type, string id, string videoId) =>
        GetMergedWatchHistory().FirstOrDefault(progress => WatchHistoryMerge.HasPlaybackPosition(progress) &&
            progress.Item.Type == type && progress.Item.Id == id && progress.VideoId == videoId);

    internal static long BeginWatchSession(MetaItem item, string videoId) =>
        WatchHistoryStore.BeginSession(LocalHistoryPath(), item.Type, item.Id, videoId);

    /// <summary>Save a device-local position or completion marker.</summary>
    public static void SaveWatchProgress(MetaItem item, string videoId, double position, double duration,
        bool completed = false, double watchedSeconds = 0, long session = 0, IReadOnlyList<PlaybackRange>? ranges = null)
    {
        if (string.IsNullOrWhiteSpace(item.Id) || string.IsNullOrWhiteSpace(videoId) ||
            !double.IsFinite(position) || !double.IsFinite(duration) || !double.IsFinite(watchedSeconds) ||
            duration <= 0 || position < 0 || position > duration) return;
        var finished = PlaybackProgressTracker.IsComplete(item.Type, watchedSeconds, duration, completed);
        if (!finished && (watchedSeconds <= 0 || position >= duration)) return;
        var snapshot = new MetaItem { Id = item.Id, Type = item.Type, Name = item.Name,
            Poster = item.Poster, ReleaseInfo = item.ReleaseInfo };
        var progress = new WatchProgress(snapshot, videoId, finished ? 0 : position, duration, DateTimeOffset.UtcNow)
            { WatchedSeconds = watchedSeconds, WatchedRanges = ranges?.ToList(), IsCompleted = finished };
        WatchHistoryStore.Save(LocalHistoryPath(), ReadLegacyHistory, progress, session);
    }

    public static void RemoveWatchProgress(WatchProgress progress)
    {
        // Keep a local marker so an older synchronized entry cannot reappear.
        var marker = new WatchProgress(progress.Item, progress.VideoId, 0, progress.DurationSeconds, DateTimeOffset.UtcNow)
            { WatchedSeconds = 0, IsCompleted = true };
        WatchHistoryStore.Save(LocalHistoryPath(), ReadLegacyHistory, marker);
    }

    /// <summary>
    /// Toggle library.
    /// </summary>
    public static bool ToggleLibrary(MetaItem item)
    {
        var library = GetLibrary().ToList();
        var existing = library.FindIndex(value => string.Equals(value.Id, item.Id, StringComparison.OrdinalIgnoreCase));
        var added = existing < 0;
        if (ActiveAccountId is { } accountId)
        {
            var state = ReadAccountLibrary(accountId);
            state.Pending.RemoveAll(edit => string.Equals(edit.Item.Id, item.Id, StringComparison.OrdinalIgnoreCase));
            state.Pending.Insert(0, new LibraryEdit(added ? item : library[existing], !added, Guid.NewGuid()));
            SaveAccountLibrary(accountId, state);
        }
        else
        {
            if (added) library.Insert(0, item);
            else library.RemoveAt(existing);
            WriteLibraryFile("library.json", library);
        }
        return added;
    }
}
