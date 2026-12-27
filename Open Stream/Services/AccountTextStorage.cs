// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Open_Stream.Services;

/// <summary>Persists potentially large account settings outside the Windows settings value store.</summary>
internal static class AccountTextStorage
{
    private static readonly object Gate = new();

    // Hash the already account-scoped key so filenames are safe and do not expose profile identifiers.
    private static string GetPath(string folder, string key) => Path.Combine(folder,
        "account-text-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))) + ".txt");

    internal static string? Read(string folder, string key, Func<string?> readLegacy, Action removeLegacy)
    {
        lock (Gate)
        {
            var path = GetPath(folder, key);
            if (File.Exists(path)) return File.ReadAllText(path);

            // Preserve settings from older installations; remove them only after a successful file write.
            var legacy = readLegacy();
            if (legacy is null) return null;
            try
            {
                Write(folder, key, legacy, removeLegacy);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Keep the setting usable and retry migration on the next read.
                DiagnosticsService.Current.Warn("Settings", $"Could not migrate account setting: {ex.Message}");
            }
            return legacy;
        }
    }

    internal static void Write(string folder, string key, string value, Action removeLegacy)
    {
        lock (Gate)
        {
            var path = GetPath(folder, key);
            var temporaryPath = path + ".tmp";
            // A failed replacement must leave the original value intact.
            try
            {
                File.WriteAllText(temporaryPath, value);
                File.Move(temporaryPath, path, overwrite: true);
            }
            finally
            {
                // Cleanup must not hide the original storage failure.
                try { File.Delete(temporaryPath); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    DiagnosticsService.Current.Warn("Settings", "Could not clean up temporary account setting.");
                }
            }
            removeLegacy();
        }
    }

    internal static void Remove(string folder, string key, Action removeLegacy)
    {
        lock (Gate)
        {
            // Clear the legacy value first so a later read cannot restore deleted data.
            removeLegacy();
            File.Delete(GetPath(folder, key));
        }
    }
}
