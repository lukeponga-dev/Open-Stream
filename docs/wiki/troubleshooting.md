# Troubleshooting

## Quick fixes for users

| Problem | What to try first |
| --- | --- |
| No titles or streams | Check your internet connection and configured add-ons. Retry the title or account sync. |
| Playback server is offline | Open **Settings > Playback server**; test a reachable server or select **Play on this device** when appropriate. |
| Downloads will not connect | Use a Debug build for local testing, or a Release build with the Open Stream Premium add-on. Enter the HTTPS origin with no path and the server token, then Connect. |
| Video buffers or fails | Read the loading stage and error, select **Back to sources**, then choose another authorised compatible source. |
| Library looks incorrect | Retry **Sync account**, return to My library, and check you are signed into the intended account. |
| App crashes or shows stale UI | Restart the app and check that your installed build is current. Report the device, app version and error. |

For more detail, see [Getting started](getting-started.md), [Playback](playback.md) or [FAQ](faq.md). The technical checks below are intended for contributors and support.

## Startup or XAML crash

Reproduce under Visual Studio and inspect the original exception, rather than treating the generated `App.InitializeComponent` exception-handler frame as the cause.

Windows crash logs are in the installed package's LocalState directory:

```text
%LOCALAPPDATA%\Packages\<package-family-name>\LocalState\startup_crash.log
```

The in-app diagnostics view also records provider and player activity. Redact credentials, private configured URLs and personal media history before sharing logs.

An earlier crash was a `System.InvalidCastException` while WinRT tried to create a CCW for a managed `RelayCommand` assigned to native `Button.Command`. The player now executes managed commands through routed Click events. Compiled `x:Bind` updates scalar text and progress; do not replace this with unsupported runtime bindings or native command marshalling.

## Empty or incorrect loading/library text

- Rebuild and redeploy the latest XAML; a stale installation may still show the old UI.
- Confirm player loading values are compiled OneWay bindings and property-change notifications are wired.
- The library notice must bind to `ViewModel.Library.EmptyVisibility` and hide while saved titles are present. Verify opening the library, returning from details after the final removal and account sync.
- Run the LibraryState and PlayerLoading regressions from [Testing](testing.md). These verify managed state and markup, not rendered pixels.

## Build or package failure

Use Visual Studio Developer PowerShell and the command in [Setup and build](setup-build.md). If compile-only succeeds but deployment fails, inspect signing, package identity, certificate and app-installer settings separately. Rebuilding a DLL does not install a newer package.

## Account or add-on sync fails

Check network connectivity, correct account and provider manifest availability. Retry **Sync account** after connection recovery. Pending edits are retained until acknowledgement, and individual manifest failures are isolated where possible. Inspect diagnostics before removing or reinstalling providers.

## No metadata or streams

Confirm the provider supports the requested resource and identifier. A configured manifest may contain a path prefix or query parameters; avoid hand-editing generated URLs. Primary metadata can be incomplete; the client tries configured fallbacks. No results may still indicate unsupported resources or unavailable providers.

## Playback server cannot connect

1. Check whether torrent playback is remote or on-device in **Settings > Playback server**.
2. For a remote service, verify the device can reach its configured HTTPS or trusted private LAN address. The default endpoint may require access to the developer's network.
3. Select **Use remote server** to validate its settings endpoint. Xbox does not automatically test the server at launch.
4. Direct media does not use the torrent server; test an authorised known-good direct source separately.
5. Choose **Play on this device** if local torrent playback is appropriate. Do not expose an unauthenticated companion service publicly.

## Buffering, then failure

Identify whether the status says source preparation, opening native media or buffering an already-open stream. For local torrents, compare actual throughput and available peers to media bitrate, check available cache space and consider a smaller authorised source. For remote playback, distinguish server availability, media endpoint/proxy response and decoder/container support. A valid HTTP response alone does not prove playable media.

The player reports the failing stage in its status card and logs technical details. Capture the source/provider type, stage, elapsed time, error code, container and storage/read error if present; then choose another authorised source. See [Playback](playback.md) and [local torrent engine](../local-torrent-server.md).
