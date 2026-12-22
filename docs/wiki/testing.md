# Testing and release verification

Use the executable regression projects from the repository root. They are console test harnesses, not test-runner projects; an exception or non-zero exit code indicates failure.

## Portable checks

```powershell
dotnet run --project tests/AddonClient/AddonClient.csproj
dotnet run --project tests/AddonSync/AddonSync.csproj
dotnet run --project tests/LibraryState/LibraryState.csproj
dotnet run --project tests/PlayerLoading/PlayerLoading.csproj
```

| Project | Coverage |
| --- | --- |
| AddonClient | Resource URI construction, metadata fallback and provider behaviour |
| AddonSync | Pending provider removals, error resilience and cancellation |
| LibraryState | Initial, empty and populated states; last-item removal and adding titles; XAML visibility binding |
| PlayerLoading | Genuine and unknown progress, bounds, property notifications, compiled loading bindings, managed command routing, options structure |

## Torrent checks

```powershell
dotnet run --project tests/TorrentBuffer/TorrentBuffer.csproj
dotnet run --project tests/TorrentDecoder/TorrentDecoder.csproj
```

The buffer harness uses synthetic local torrents, bounded storage, range reads, startup, seeking and cancellation. The Windows decoder harness uses a local MP4 and a loopback peer connection; supply an authorised MKV fixture of at least nine seconds to exercise the optional Matroska path:

```powershell
dotnet run --project tests/TorrentDecoder/TorrentDecoder.csproj -- sample.mkv
```

See [local torrent engine](../local-torrent-server.md) for details. These harnesses do not validate public swarms or Xbox hardware.

## Manual Windows and Xbox smoke tests

| Workflow | Expected behaviour |
| --- | --- |
| Startup and server offline | Home opens; browsing remains available without a reachable playback server |
| Account and provider sync | Sign in or restore; pending removals survive retry; failures are reported without wiping existing providers |
| Metadata fallback | A supported title/series shows correct metadata and episode selection when the primary is incomplete |
| Library | Empty notice is absent with titles; remove the final title and confirm notice; add or sync titles and confirm it disappears |
| Direct media | Play an authorised supported direct URL, seek, pause and resume |
| Remote media | Test a reachable configured service, play an authorised source; simulate an unreachable server and confirm useful error |
| Local torrent | Play an authorised seeded fixture; seek forward/back, cancel startup, switch mode and verify cache/session cleanup |
| Buffering | Check stage, elapsed time, measured/indeterminate progress, recovery, failure and Back navigation |
| Controller and options | Confirm focus through all sections, Y options, selection of tracks/speed, B/Close and correct return focus |
| Visual quality | Verify small windows, Xbox effective-pixel layout, readable text, no overlapping chrome and no false status notices |

Capture the device, OS, app version, configuration, source/container, actual result and diagnostics for failures. Do not include session credentials, private provider URLs or personal viewing history in shared logs.

## Verification record

| Check | Status on 20 December 2026 |
| --- | --- |
| Windows x64 Debug compile-only build | Previously passed; not rebuilt for this documentation-only update |
| AddonClient, AddonSync, LibraryState and PlayerLoading | Passed; all four rerun successfully against fcb30e8 |
| TorrentBuffer and TorrentDecoder | Available; not rerun for this documentation update |
| Visual Windows smoke test for the current UI | Not fully verified |
| Physical Xbox and live source playback | Pending |
| Signed Release Native AOT deployment | Pending |
| Microsoft Store certification | Pending |

## Release gate

Before submitting a release, verify signed packaging and installation on target hardware, complete the smoke tests, validate screenshots and Store declarations against that candidate, and review the published privacy policy. Review GPL-3.0-only distribution obligations, third-party dependency licenses, and the intended Store packaging and distribution terms before publishing binaries. A compile-only build or managed regression pass is insufficient evidence of Store readiness.
