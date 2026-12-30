// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only

namespace Open_Stream.Models;

/// <summary>A browseable catalogue and its originating add-on.</summary>
public sealed record DiscoverCatalogOption(AddonEndpoint Addon, AddonCatalog Catalog, string Provider)
{
    public string Label => $"{(string.IsNullOrWhiteSpace(Catalog.Name) ? Catalog.Id : Catalog.Name)} · {Provider}";
}

/// <summary>A media type exposed by installed catalogues.</summary>
public sealed record DiscoverTypeOption(string Type)
{
    public string Label => Type switch { "movie" => "Movies", "series" => "Series", _ => Type };
}
