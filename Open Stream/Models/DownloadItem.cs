// Open Stream - Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
namespace Open_Stream.Models;

/// <summary>Snapshot of a download reported by the server.</summary>
public sealed record DownloadItem(string Id, string Title, DownloadStatus Status, long BytesReceived, long? TotalBytes, string? Error = null)
{
    // Unknown lengths remain indeterminate rather than reporting false progress.
    public double? Progress => TotalBytes is > 0 ? Math.Clamp(100d * BytesReceived / TotalBytes.Value, 0, 100) : null;
}
