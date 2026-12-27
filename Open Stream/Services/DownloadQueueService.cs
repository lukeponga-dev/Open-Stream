// SPDX-License-Identifier: GPL-3.0-only
using Open_Stream.Models;
using System.Text.Json;

namespace Open_Stream.Services;

internal sealed class DownloadQueueService(DownloadServerClient client)
{
    // Parse explicitly so Native AOT never needs reflection-based serializers.
    public async Task<DownloadItem[]> List(CancellationToken ct) =>
        (await client.Send("/jobs", null, ct)).EnumerateArray().Select(j => new DownloadItem(
            j.GetProperty("id").GetGuid().ToString(), j.GetProperty("title").GetString()!,
            Enum.Parse<DownloadStatus>(j.GetProperty("status").GetString()!),
            j.GetProperty("bytes").GetInt64(), j.GetProperty("total").GetInt64())).ToArray();

    public Task Add(Uri source, string title, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer))
        {
            json.WriteStartObject();
            json.WriteString("url", source.AbsoluteUri);
            json.WriteString("title", title);
            json.WriteEndObject();
        }
        return client.Send("/jobs", System.Text.Encoding.UTF8.GetString(buffer.ToArray()), ct);
    }

    public Task<JsonElement> Action(DownloadItem item, string action, CancellationToken ct) =>
        client.Send($"/jobs/{item.Id}/{action}", "{}", ct);
}
