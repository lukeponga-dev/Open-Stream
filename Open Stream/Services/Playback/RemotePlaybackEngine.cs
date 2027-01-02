// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Net.Http;
using Open_Stream.Models;

namespace Open_Stream.Services;

/// <summary>Resolves server-backed streams and probes the media endpoint before native playback.</summary>
internal sealed class RemotePlaybackEngine
{
    // Reuse connections; each probe supplies its own bounded timeout.
    private static readonly HttpClient MediaProbe = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Resolves a request with a service URI while retaining title and episode identity.</summary>
    public async Task<PlaybackRequest> ResolveAsync(StreamPlaybackRequest pending, CancellationToken token)
    {
        var uri = await new StremioStreamingServiceClient().ResolveTorrentAsync(
            pending.ServiceUri!, pending.Stream, token);
        token.ThrowIfCancellationRequested();
        return new PlaybackRequest(uri, pending.Title, pending.Stream.Provider, pending.Item, pending.VideoId, pending.Stream);
    }

    /// <summary>Checks the prepared media URL with a small HTTP range request.</summary>
    public async Task ProbeAsync(Uri uri, CancellationToken token)
    {
            using (var probeTimeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                probeTimeout.CancelAfter(TimeSpan.FromSeconds(15));
                using var probeRequest = new HttpRequestMessage(HttpMethod.Get, uri);
                // Inspect headers without downloading the full video.
                probeRequest.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 0);
                using var probeResponse = await MediaProbe.SendAsync(probeRequest,
                    HttpCompletionOption.ResponseHeadersRead, probeTimeout.Token);
                if (!probeResponse.IsSuccessStatusCode && probeResponse.StatusCode != System.Net.HttpStatusCode.RequestedRangeNotSatisfiable)
                    throw new HttpRequestException($"Media server returned HTTP {(int)probeResponse.StatusCode} ({probeResponse.ReasonPhrase})");
                // A successful HTTP status alone does not guarantee media: proxies can return HTML or JSON.
                var mediaType = probeResponse.Content.Headers.ContentType?.MediaType;
                if (mediaType is "text/html" or "application/json" or "application/xml")
                    throw new InvalidDataException($"The URL returned {mediaType} instead of playable media");
            }
    }
}