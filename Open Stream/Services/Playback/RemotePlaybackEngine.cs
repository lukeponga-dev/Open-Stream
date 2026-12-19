using System.Net.Http;
using Open_Stream.Models;

namespace Open_Stream.Services;

internal sealed class RemotePlaybackEngine
{
    private static readonly HttpClient MediaProbe = new() { Timeout = Timeout.InfiniteTimeSpan };

    public async Task<PlaybackRequest> ResolveAsync(StreamPlaybackRequest pending, CancellationToken token)
    {
        var uri = await new StremioStreamingServiceClient().ResolveTorrentAsync(
            pending.ServiceUri!, pending.Stream, token);
        token.ThrowIfCancellationRequested();
        return new PlaybackRequest(uri, pending.Title, pending.Stream.Provider, pending.Item, pending.VideoId);
    }

    public async Task ProbeAsync(Uri uri, CancellationToken token)
    {
            using (var probeTimeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                probeTimeout.CancelAfter(TimeSpan.FromSeconds(15));
                using var probeRequest = new HttpRequestMessage(HttpMethod.Get, uri);
                probeRequest.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(0, 0);
                using var probeResponse = await MediaProbe.SendAsync(probeRequest,
                    HttpCompletionOption.ResponseHeadersRead, probeTimeout.Token);
                if (!probeResponse.IsSuccessStatusCode && probeResponse.StatusCode != System.Net.HttpStatusCode.RequestedRangeNotSatisfiable)
                    throw new HttpRequestException($"Media server returned HTTP {(int)probeResponse.StatusCode} ({probeResponse.ReasonPhrase})");
                var mediaType = probeResponse.Content.Headers.ContentType?.MediaType;
                if (mediaType is "text/html" or "application/json" or "application/xml")
                    throw new InvalidDataException($"The URL returned {mediaType} instead of playable media");
            }
    }
}