# Testing and release verification

Use the executable regression projects from the repository root. They are console test harnesses, not test-runner projects; an exception or non-zero exit code indicates failure.

## Portable checks

```powershell
dotnet run --project tests/AddonClient/AddonClient.csproj
dotnet run --project tests/AddonSync/AddonSync.csproj
dotnet run --project tests/LibraryState/LibraryState.csproj
dotnet run --project tests/PlayerLoading/PlayerLoading.csproj
dotnet run --project tests/ContinueWatching/ContinueWatching.csproj
dotnet run --project tests/AccountStorage/AccountStorage.csproj
```

| Project | Coverage |
| --- | --- |
| AddonClient | Resource URI construction, metadata fallback, provider behaviour, catalogue cache reuse, RD+ labels, and complete versus partial playback-server downloads |
| AddonSync | Pending provider removals, error resilience and cancellation |
| LibraryState | Initial, empty and populated states; last-item removal and adding titles; XAML visibility binding |
| ContinueWatching | Playback intervals, completion thresholds, ordered persistence and stale sessions |
| AccountStorage | Large stored values, legacy migration, profile isolation, Discover filters and sign-out |
| PlayerLoading | Genuine and unknown progress, bounds, property notifications, compiled loading bindings, custom transport command routing, options structure, details hero layout and desktop rail sizing |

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
| Startup and server offline | Navy/cyan logo-only native splash appears; Home opens without a forced splash delay and browsing remains available without a reachable playback server |
| Account and provider sync | Sign in or restore; pending removals survive retry; failures are reported without wiping existing providers |
| Stremio profile switching (new, live verification pending) | Switch between main and secondary profiles; check correct/incorrect PIN, isolated add-ons/library/history, restricted add-on editing, restart restoration and return to main; verify sign-out clears sessions |
| Metadata fallback | A supported title/series shows correct metadata and episode selection when the primary is incomplete |
| Library | Empty notice is absent with titles; remove the final title and confirm notice; add or sync titles and confirm it disappears |
| Direct media | Open Settings → Playback Lab, select Play direct stream to play the preconfigured authorised Big Buck Bunny MP4; verify audible playback, seeking, pause/resume, and Back. Test compatibility audio retry separately where eligible. |
| Remote media | Test a reachable configured service, play an authorised source; simulate an unreachable server and confirm useful error |
| Local torrent | Play an authorised seeded fixture; seek forward/back, cancel startup, switch mode and verify cache/session cleanup |
| Buffering | Check stage, elapsed time, measured/indeterminate progress, recovery, failure and Back navigation |
| Controller and options | Confirm rail focus, custom chrome reveal/hide, A selection, 10-second shoulders, 60-second triggers, Y subtitles, gear audio/speed, B/Close and return focus |
| Visual quality | Verify small windows, Xbox effective-pixel layout, readable text, no overlapping chrome and no false status notices |

Capture the device, OS, app version, configuration, source/container, actual result and diagnostics for failures. Do not include session credentials, private provider URLs or personal viewing history in shared logs.

## Verification record

| Check | Latest recorded status (27 December 2026) |
| --- | --- |
| Windows x64 Debug project build | Passed on 27 December 2026 |
| Windows x64 Debug compile-only build | Previously passed before logo-only splash restoration; 27 December project build also passed |
| AddonClient, AddonSync, LibraryState and PlayerLoading | Passed again on 27 December; exit code 0 for each |
| TorrentBuffer | Open on 27 December: bounded-writer checks passed, then cleanup threw `ObjectDisposedException` from disposed MonoTorrent `StoppingMode` cancellation state; prior pass remains unconfirmed |
| TorrentDecoder (Windows MP4) | Passed again on 27 December; media opened, playback and seek completed over loopback P2P |
| Restored splash resources | Verified all five scale dimensions; scale-100 PNG matches the supplied logo-only source byte-for-byte; no fullscreen overlay |
| Visual Windows smoke test for the current UI | Not fully verified |
| Physical Xbox and live source playback | Passed (owner-reported; live audio and subtitles confirmed) |
| Signed Release Native AOT package testing | Passed (owner-reported; exact package and device evidence not recorded here) |
| Microsoft Store certification | Pending |

Later Continue Watching, TV layout, catalogue-loading, RD+ and Downloads changes are outside the 27 December record above. Those dated results are left in place.

## Release gate

Before submitting a release, verify signed packaging and installation on target hardware, complete the smoke tests, validate screenshots and Store declarations against that candidate, and review the published privacy policy. Review GPL-3.0-only distribution obligations, third-party dependency licenses, and the intended Store packaging and distribution terms before publishing binaries. A compile-only build or managed regression pass is insufficient evidence of Store readiness.
