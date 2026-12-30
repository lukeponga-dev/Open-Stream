// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Open_Stream.Models;

/// <summary>A browseable catalogue and its originating add-on.</summary>
public sealed record DiscoverCatalogOption(AddonEndpoint Addon, AddonCatalog Catalog, string Provider)
{
    // Configured manifest URLs may include credentials. Store only a stable fingerprint.
    public string SelectionKey => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        $"{Addon.ManifestUri.AbsoluteUri}\n{Catalog.Type}\n{Catalog.Id}")));

    public static bool UsesYears(System.Collections.Generic.IReadOnlyList<string> values) =>
        values.Count > 0 && values.All(value => value.Length == 4 && value.All(char.IsAsciiDigit));

    public string Label => $"{(string.IsNullOrWhiteSpace(Catalog.Name) ? Catalog.Id : Catalog.Name)} · {Provider}";
}

/// <summary>A media type exposed by installed catalogues.</summary>
public sealed record DiscoverTypeOption(string Type)
{
    public string Label => Type switch { "movie" => "Movies", "series" => "TV Series", _ => Type.Replace('_', ' ') };
}
