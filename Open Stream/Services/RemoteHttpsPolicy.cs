// Open Stream - Native media discovery and playback for Windows and Xbox.
// Copyright (C) 2026 Kiwi Cloud
// SPDX-License-Identifier: GPL-3.0-only
// See NOTICE.md and LICENSE.txt in the repository root for the terms and warranty disclaimer.

using System.Net;

namespace Open_Stream.Services;

/// <summary>
/// Decides whether a streaming-server URL is acceptable under the
/// "require HTTPS for remote servers" setting. Loopback and private-network
/// servers (a Stremio server on the same LAN) may stay on HTTP; anything
/// reachable over the internet must use HTTPS when the setting is enabled.
/// </summary>
internal static class RemoteHttpsPolicy
{
    internal static bool IsAllowed(Uri url, bool requireHttpsForRemote) =>
        !requireHttpsForRemote ||
        url.Scheme == Uri.UriSchemeHttps ||
        IsLocalHost(url.Host);

    internal static bool IsLocalHost(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
            return true;
        if (!IPAddress.TryParse(host, out var address)) return false;
        if (IPAddress.IsLoopback(address)) return true;
        var bytes = address.GetAddressBytes();
        return address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
            (bytes[0] == 10 ||
             (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
             (bytes[0] == 192 && bytes[1] == 168) ||
             (bytes[0] == 169 && bytes[1] == 254));
    }
}
