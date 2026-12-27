// SPDX-License-Identifier: GPL-3.0-only
using Windows.Services.Store;

namespace Open_Stream.Services;

internal static class DownloadService
{
    public static readonly DownloadServerClient Server = new();
    public static readonly DownloadQueueService Queue = new(Server);

    // Debug builds can exercise the server before the Store add-on is provisioned.
    public static async Task<bool> HasAccess()
    {
#if DEBUG
        await Task.CompletedTask;
        return true;
#else
        var license = await StoreContext.GetDefault().GetAppLicenseAsync();
        return license.AddOnLicenses.Values.Any(x => x.IsActive && x.InAppOfferToken == "OpenStreamPremium");
#endif
    }
}
