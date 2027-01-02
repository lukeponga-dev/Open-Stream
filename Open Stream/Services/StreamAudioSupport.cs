// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only

using System;

namespace Open_Stream.Services;

/// <summary>Chooses software audio when the native player is likely to open a silent stream.</summary>
internal static class StreamAudioSupport
{
    private static readonly string[] SoftwareContainers = [".mkv", ".avi", ".webm", ".ts", ".m2ts"];
    private static readonly string[] SoftwareCodecs =
        ["TRUEHD", "ATMOS", "DTS-HD", "DTS", "EAC3", "E-AC-3", "E-AC3", "DDP", "AC3", "AC-3", "FLAC", "OPUS", "LPCM"];
    private static readonly string[] NativeSafeSubtypes = ["AAC", "MP3", "MPEG", "PCM", "WMA", "WMAUDIO2", "WMAUDIO3"];

    /// <summary>Prefer FFmpeg for containers and codecs the native pipeline often renders without sound.</summary>
    internal static bool PreferSoftwareAudio(string? uri, string? filename, string? title, string? name, string? description)
    {
        if (HasSoftwareContainer(uri) || HasSoftwareContainer(filename) ||
            HasSoftwareContainer(title) || HasSoftwareContainer(name))
            return true;
        var text = string.Join(" ", uri, filename, title, name, description);
        if (string.IsNullOrWhiteSpace(text)) return false;
        foreach (var codec in SoftwareCodecs)
            if (text.Contains(codec, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Retry after native open when the reported audio subtype is not a typical Windows decoder format.</summary>
    internal static bool NativeSubtypeNeedsSoftware(string? subtype)
    {
        if (string.IsNullOrWhiteSpace(subtype)) return false;
        var value = subtype.Trim().ToUpperInvariant();
        foreach (var safe in NativeSafeSubtypes)
            if (value.Contains(safe, StringComparison.Ordinal)) return false;
        foreach (var codec in SoftwareCodecs)
            if (value.Contains(codec, StringComparison.Ordinal)) return true;
        return false;
    }

    // Match file extensions only. A host such as example.ts.net must not force software audio.
    private static bool HasSoftwareContainer(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var path = value.Trim();
        if (Uri.TryCreate(path, UriKind.Absolute, out var uri))
            path = uri.AbsolutePath;
        var cut = path.IndexOfAny(['?', '#']);
        if (cut >= 0) path = path[..cut];
        foreach (var container in SoftwareContainers)
            if (path.EndsWith(container, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
