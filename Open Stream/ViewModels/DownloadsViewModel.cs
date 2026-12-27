// SPDX-License-Identifier: GPL-3.0-only
using Open_Stream.Models;
using Open_Stream.Services;

namespace Open_Stream.ViewModels;

internal sealed class DownloadsViewModel : ViewModelBase
{
    public DownloadItem[] Items { get; private set; } = [];
    // Keep the selected job stable when another client changes the queue.
    public async Task Refresh(CancellationToken ct) => Items = await DownloadService.Queue.List(ct);
    public static string Label(DownloadItem item) =>
        $"{item.Title}   |   {item.Status}   {item.BytesReceived / 1048576d:0.0} MB   {item.Progress:0}%";
    public static string? Command(DownloadStatus status) => status switch
    {
        DownloadStatus.Downloading or DownloadStatus.Queued => "pause",
        DownloadStatus.Paused or DownloadStatus.Failed => "resume",
        DownloadStatus.Completed => "play",
        _ => null
    };
}
