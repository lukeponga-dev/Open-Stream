// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Generic;

namespace Open_Stream.Models;

/// <summary>A home row supplied by one installed add-on catalogue.</summary>
public sealed class HomeCatalogShelf
{
    public HomeCatalogShelf(string title, string provider, int order, IReadOnlyList<MetaItem> items)
    {
        Title = title;
        Provider = provider;
        Order = order;
        Items = items;
    }

    public string Title { get; }
    public string Provider { get; }
    public int Order { get; }
    public IReadOnlyList<MetaItem> Items { get; }
}
