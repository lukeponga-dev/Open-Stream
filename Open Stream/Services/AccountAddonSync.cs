using Open_Stream.Models;
using Open_Stream.Services;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Open_Stream.Services;

internal static class AccountAddonSync
{
    /// <summary>
    /// Synchronize the account collection with the remote service.
    /// </summary>
    public static async Task<int> SyncAsync(StremioAccountClient accountClient,
        StremioAddonClient addonClient, string accountId, string authKey, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var descriptors = (await accountClient.GetAddonCollectionAsync(authKey, cancellationToken)).ToList();
        var removedUrls = PrototypeSettings.GetRemovedAddonUrls(accountId);
        var changed = descriptors.RemoveAll(item => removedUrls.Contains(item.TransportUrl.TrimEnd('/'))) > 0;
        var urls = descriptors.Select(item => item.TransportUrl.TrimEnd('/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var priorStream = PrototypeSettings.GetStreamAddons(accountId);
        var priorMeta = PrototypeSettings.GetMetadataAddons(accountId);
        var streamAddons = new List<AddonEndpoint>();
        var metadataAddons = new List<AddonEndpoint>();
        foreach (var addon in priorStream)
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
                streamAddons.Add(addon);
                metadataAddons.Add(priorMeta.FirstOrDefault(item => item.ManifestUri == addon.ManifestUri) ?? addon);
            }
        }
        foreach (var descriptor in descriptors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Uri.TryCreate(descriptor.TransportUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps) continue;
            try
            {
                var manifest = descriptor.Manifest ?? await addonClient.GetManifestAsync(uri, cancellationToken);
                bool HasResource(string name) => manifest.Resources.Any(resource =>
                    resource.ValueKind == System.Text.Json.JsonValueKind.String && resource.GetString() == name ||
                    resource.ValueKind == System.Text.Json.JsonValueKind.Object &&
                    resource.TryGetProperty("name", out var value) && value.GetString() == name);
                if (HasResource("stream")) streamAddons.Add(new AddonEndpoint(manifest.Name, uri));
                if (HasResource("meta")) metadataAddons.Add(new AddonEndpoint(manifest.Name, uri));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception exception)
            {
                DiagnosticsService.Current.Warn("addon-sync", $"Manifest {uri.Host} failed: {exception.GetType().Name}");
                var prior = priorStream.FirstOrDefault(item => item.ManifestUri == uri);
                if (prior is not null) streamAddons.Add(prior);
                metadataAddons.Add(priorMeta.FirstOrDefault(item => item.ManifestUri == uri) ?? new AddonEndpoint(uri.Host, uri));
            }
        }
        // The final provider may complete just as cancellation is requested.
        // Avoid writing a collection after cancellation has already been requested.
        cancellationToken.ThrowIfCancellationRequested();
        PrototypeSettings.SetStreamAddons(streamAddons, accountId);
        PrototypeSettings.SetMetadataAddons(metadataAddons, accountId);
        if (changed)
            await accountClient.SetAddonCollectionAsync(authKey, descriptors, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        PrototypeSettings.ClearRemovedAddons(accountId);

        return streamAddons.Count;
    }
}
