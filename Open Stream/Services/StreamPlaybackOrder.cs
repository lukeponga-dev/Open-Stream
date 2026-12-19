// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using Open_Stream.Models;

using System.Collections.Generic;
using System.Linq;

namespace Open_Stream.Services;

public static class StreamPlaybackOrder
{
    // Availability estimates only: add-on counts can be stale, and a direct
    // URL can still expire or contain a codec the device cannot decode.
    /// <summary>
    /// Order stream candidates for playback selection.
    /// </summary>
    public static IEnumerable<StreamItem> Order(IEnumerable<StreamItem> streams) => streams
        .Select(stream => new
        {
            Stream = stream,
            Seeds = StreamSeederCount.Read(stream.AdditionalSources, stream.Description, stream.Title, stream.Name),
            Size = StreamFileSize.Read(stream)
        })
        .OrderBy(item => item.Stream.Resolution.Kind == StreamResolutionKind.NativeDirect ? 0
            : item.Stream.Resolution.Kind != StreamResolutionKind.RequiresStreamingService ? 4
            : item.Seeds is > 0 ? 1
            : item.Seeds is null ? 2 : 3)
        .ThenByDescending(item => item.Stream.Resolution.Kind == StreamResolutionKind.RequiresStreamingService
            ? item.Seeds : null)
        .ThenBy(item => item.Size ?? long.MaxValue)
        .Select(item => item.Stream);
}

