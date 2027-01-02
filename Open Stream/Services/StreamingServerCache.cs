// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System;
using System.Collections.Generic;
using System.Text.Json;
using Open_Stream.Models;

namespace Open_Stream.Services;

/// <summary>
/// Reads Stremio streaming-server torrent stats and marks sources whose
/// selected file is already fully downloaded on that server.
/// </summary>
public sealed class StreamingServerCache
{
    public static StreamingServerCache Empty { get; } = new(new Dictionary<string, CachedTorrent>(StringComparer.OrdinalIgnoreCase));

    private readonly IReadOnlyDictionary<string, CachedTorrent> _torrents;

    private StreamingServerCache(IReadOnlyDictionary<string, CachedTorrent> torrents) => _torrents = torrents;

    /// <summary>
    /// Parse the server stats document. Unknown or incomplete entries are ignored.
    /// </summary>
    public static StreamingServerCache Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Empty;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return Empty;
            var torrents = new Dictionary<string, CachedTorrent>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                if (!IsInfoHash(property.Name) || property.Value.ValueKind != JsonValueKind.Object) continue;
                if (ReadTorrent(property.Value) is { } torrent)
                    torrents[property.Name] = torrent;
            }
            return torrents.Count == 0 ? Empty : new StreamingServerCache(torrents);
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    /// <summary>
    /// Mark a stream when the configured server already holds the selected file.
    /// </summary>
    public void Mark(StreamItem stream)
    {
        stream.ServerCached = IsDownloaded(stream);
    }

    /// <summary>
    /// True when the selected torrent file is fully downloaded on the server.
    /// </summary>
    public bool IsDownloaded(StreamItem stream)
    {
        var hash = ReadInfoHash(stream);
        if (hash is null || !_torrents.TryGetValue(hash, out var torrent)) return false;
        return torrent.IsFileComplete(stream.FileIndex);
    }

    internal static string? ReadInfoHash(StreamItem stream)
    {
        var value = stream.InfoHash?.Trim();
        if (string.IsNullOrWhiteSpace(value) &&
            Uri.TryCreate(string.IsNullOrWhiteSpace(stream.Url) ? stream.ExternalUrl : stream.Url, UriKind.Absolute, out var magnetUri) &&
            string.Equals(magnetUri.Scheme, "magnet", StringComparison.OrdinalIgnoreCase))
        {
            foreach (var part in magnetUri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var separator = part.IndexOf('=');
                if (separator < 0) continue;
                var key = Uri.UnescapeDataString(part[..separator]);
                var magnetValue = Uri.UnescapeDataString(part[(separator + 1)..]);
                if (!key.Equals("xt", StringComparison.OrdinalIgnoreCase) ||
                    !magnetValue.StartsWith("urn:btih:", StringComparison.OrdinalIgnoreCase))
                    continue;
                value = magnetValue["urn:btih:".Length..];
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(value) || !IsInfoHash(value)) return null;
        return value.ToLowerInvariant();
    }

    private static CachedTorrent? ReadTorrent(JsonElement value)
    {
        if (!value.TryGetProperty("downloaded", out var downloadedElement) ||
            downloadedElement.ValueKind != JsonValueKind.Number ||
            !downloadedElement.TryGetInt64(out var downloaded) ||
            downloaded < 0)
            return null;

        var files = new List<long>();
        if (value.TryGetProperty("files", out var filesElement) && filesElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var file in filesElement.EnumerateArray())
            {
                if (file.ValueKind != JsonValueKind.Object ||
                    !file.TryGetProperty("length", out var lengthElement) ||
                    lengthElement.ValueKind != JsonValueKind.Number ||
                    !lengthElement.TryGetInt64(out var length) ||
                    length < 0)
                    return null;
                files.Add(length);
            }
        }

        return files.Count == 0 ? null : new CachedTorrent(downloaded, files);
    }

    private static bool IsInfoHash(string value)
    {
        if (value.Length is not (40 or 64)) return false;
        foreach (var character in value)
        {
            if (!Uri.IsHexDigit(character)) return false;
        }
        return true;
    }

    private sealed record CachedTorrent(long Downloaded, IReadOnlyList<long> Files)
    {
        public bool IsFileComplete(int? fileIndex)
        {
            long total = 0;
            foreach (var length in Files) total += length;
            // Torrent stats report one downloaded byte count, so a selected file
            // is treated as present only when the whole torrent is complete.
            if (total <= 0 || Downloaded < total) return false;
            if (fileIndex is int index && (index < 0 || index >= Files.Count)) return false;
            return true;
        }
    }
}
