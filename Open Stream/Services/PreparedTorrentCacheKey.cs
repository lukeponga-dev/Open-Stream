// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

namespace Open_Stream.Services;

/// <summary>
/// Builds the cache key for a prepared remote torrent URL. Every input that can
/// change which file the server selects or which trackers the playback URL
/// carries must be part of the key: when the add-on does not select a file
/// (file index -1), the server guesses using <c>fileMustInclude</c>, so two
/// episodes of the same multi-file torrent differ only by that filter.
/// </summary>
internal static class PreparedTorrentCacheKey
{
    internal static string Build(Uri serviceRoot, string infoHash, int fileIndex,
        string? fileMustInclude, IEnumerable<string> sources) =>
        string.Join("\n",
            serviceRoot.AbsoluteUri,
            infoHash,
            fileIndex.ToString(),
            fileMustInclude?.Trim() ?? "",
            string.Join("\n", sources.Distinct(StringComparer.Ordinal).OrderBy(source => source, StringComparer.Ordinal)));
}
