// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using Open_Stream.Models;
using Open_Stream.Services;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Open_Stream.Services;

/// <summary>Merges account add-ons with locally configured providers and pending removals.</summary>
internal static class AccountAddonSync
{
    /// <summary>
    /// Synchronize the account collection with the remote service.
    /// </summary>
    public static async Task<int> SyncAsync(StremioAccountClient accountClient,
        StremioAddonClient addonClient, string accountId, string authKey, CancellationToken cancellationToken, bool allowWrites = true)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var descriptors = (await accountClient.GetAddonCollectionAsync(authKey, cancellationToken)).ToList();
        // Pending removals take precedence over the downloaded account collection.
        var removedUrls = allowWrites ? PrototypeSettings.GetRemovedAddonUrls(accountId) : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var changed = descriptors.RemoveAll(item => removedUrls.Contains(item.TransportUrl.TrimEnd('/'))) > 0;
        var urls = descriptors.Select(item => item.TransportUrl.TrimEnd('/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var priorStream = PrototypeSettings.GetStreamAddons(accountId);
        var priorMeta = PrototypeSettings.GetMetadataAddons(accountId);
        var streamAddons = new List<AddonEndpoint>();
        var metadataAddons = new List<AddonEndpoint>();
        // Upload locally configured providers that are absent from the remote collection.
        foreach (var addon in priorStream.Where(_ => allowWrites))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var url = addon.ManifestUri.AbsoluteUri;
            if (removedUrls.Contains(url.TrimEnd('/')) || !urls.Add(url.TrimEnd('/'))) continue;
            try
            {
                var manifest = await addonClient.GetManifestAsync(addon.ManifestUri, cancellationToken);
                descriptors.Add(new StremioAddonDescriptor { Manifest = manifest, TransportUrl = url });
                changed = true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception exception)
            {
                DiagnosticsService.Current.Warn("addon-sync", $"Manifest {addon.ManifestUri.Host} failed: {exception.GetType().Name}");
                // Preserve an existing local source if its manifest is temporarily unavailable.
                streamAddons.Add(addon);
                metadataAddons.Add(priorMeta.FirstOrDefault(item => item.ManifestUri == addon.ManifestUri) ?? addon);
            }
        }
        // Classify descriptors independently so one unreachable provider cannot abort the merge.
        foreach (var descriptor in descriptors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Uri.TryCreate(descriptor.TransportUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) continue;
            try
            {
                var manifest = descriptor.Manifest ?? await addonClient.GetManifestAsync(uri, cancellationToken);
                // Manifests accept either a resource name or a resource descriptor object.
                bool HasResource(string name) => manifest.Resources.Any(resource =>
                    resource.ValueKind == System.Text.Json.JsonValueKind.String && resource.GetString() == name ||
                    resource.ValueKind == System.Text.Json.JsonValueKind.Object &&
                    resource.TryGetProperty("name", out var value) && value.GetString() == name);
                if (HasResource("stream") || HasResource("subtitles")) streamAddons.Add(new AddonEndpoint(manifest.Name, uri));
                if (HasResource("meta")) metadataAddons.Add(new AddonEndpoint(manifest.Name, uri));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception exception)
            {
                DiagnosticsService.Current.Warn("addon-sync", $"Manifest {uri.Host} failed: {exception.GetType().Name}");
                var prior = priorStream.FirstOrDefault(item => item.ManifestUri == uri);
                // Retain known stream support; keep the provider eligible for a later metadata probe.
                if (prior is not null) streamAddons.Add(prior);
                metadataAddons.Add(priorMeta.FirstOrDefault(item => item.ManifestUri == uri) ?? new AddonEndpoint(uri.Host, uri));
            }
        }
        // The final provider may complete just as cancellation is requested.
        // Avoid writing a collection after cancellation has already been requested.
        cancellationToken.ThrowIfCancellationRequested();
        PrototypeSettings.SetStreamAddons(streamAddons, accountId);
        PrototypeSettings.SetMetadataAddons(metadataAddons, accountId);
        // Send a remote collection update only when local additions or removals changed it.
        if (allowWrites && changed)
            await accountClient.SetAddonCollectionAsync(authKey, descriptors, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        // Acknowledge removals only after the required remote update succeeds.
        if (allowWrites) PrototypeSettings.ClearRemovedAddons(accountId);

        return streamAddons.Count;
    }
}
