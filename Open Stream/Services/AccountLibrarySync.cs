// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using Open_Stream.Models;
using Open_Stream.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Open_Stream.Services;

internal static class AccountLibrarySync
{
    // Serialize library sync operations so concurrent requests cannot overwrite one another's acknowledged revisions.
    private static readonly SemaphoreSlim SyncGate = new(1);

    public static async Task SyncChangeAsync(StremioAccountClient client)
    {
        var accountId = PrototypeSettings.ActiveAccountId;
        if (accountId is null) return;
        try
        {
            var session = client.TryGetSession();
            if (session is null) return;
            var user = await client.GetUserAsync(session.AuthKey);
            if (string.Equals(user.Id, accountId, StringComparison.Ordinal))
                await SyncAsync(client, accountId, session.AuthKey);
        }
        catch (Exception exception)
        {
            DiagnosticsService.Current.Warn("library", "Library change will retry on the next account sync: " + exception.Message);
        }
    }

    /// <summary>
    /// Synchronize the account collection with the remote service.
    /// </summary>
    public static async Task SyncAsync(StremioAccountClient client, string accountId, string authKey,
        CancellationToken cancellationToken = default)
    {
        await SyncGate.WaitAsync(cancellationToken);
        try
        {
            var remote = await client.GetLibraryAsync(authKey, cancellationToken);
            // Keep the most recently modified remote record for each non-empty ID.
            var items = remote.Where(item => !string.IsNullOrWhiteSpace(item.Id))
                .GroupBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.MaxBy(item => item.ModifiedAt)!,
                    StringComparer.OrdinalIgnoreCase);

            var pending = PrototypeSettings.ReadAccountLibrary(accountId).Pending;
            var changes = new List<StremioLibraryItem>();
            var now = DateTimeOffset.UtcNow;
            foreach (var edit in pending)
            {
                var item = edit.Item;
                items.TryGetValue(item.Id, out var previous);
                // Skip edits already reflected remotely; temporary entries still need promotion.
                if (edit.Removed ? previous is null || previous.Removed : previous is { Removed: false, Temp: false })
                    continue;
                // Preserve the remote creation time and state when applying a local edit.
                var updated = new StremioLibraryItem
                {
                    Id = item.Id, Name = item.Name, Type = item.Type, Poster = item.Poster,
                    Removed = edit.Removed, Temp = false,
                    CreatedAt = previous?.CreatedAt ?? now, ModifiedAt = now,
                    State = previous?.State ?? new StremioLibraryItemState(),
                    PosterShape = previous?.PosterShape ?? "poster", BehaviorHints = previous?.BehaviorHints
                };
                changes.Add(updated);
                items[item.Id] = updated;
            }

            // Keep pending edits until the server acknowledges the upload.
            await client.PutLibraryChangesAsync(authKey, changes, cancellationToken);

            // The library can be edited while the network request is in flight.
            // Acknowledge only the revisions included in this request.
            var latest = PrototypeSettings.ReadAccountLibrary(accountId);
            var acknowledged = pending.Select(edit => edit.Revision).ToHashSet();
            latest.Pending.RemoveAll(edit => acknowledged.Contains(edit.Revision));
            latest.Items = items.Values.Where(item => !item.Removed && !item.Temp)
                .OrderByDescending(item => item.ModifiedAt)
                .Select(item => new MetaItem
                {
                    Id = item.Id, Name = item.Name, Type = item.Type, Poster = item.Poster
                }).ToList();
            PrototypeSettings.SaveAccountLibrary(accountId, latest);
            // Cache remote playback state separately, without uploading or changing server watch history.
            cancellationToken.ThrowIfCancellationRequested();
            PrototypeSettings.SaveSyncedWatchHistory(accountId, items.Values);
        }
        finally
        {
            SyncGate.Release();
        }
    }
}
