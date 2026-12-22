# Features and validation status

The following features are present in source revision `fcb30e8` (reviewed 20 December 2026). Automated checks cover specific behaviors; they do not establish complete device compatibility.

| Feature | Implemented behavior | Latest recorded evidence |
| --- | --- | --- |
| Discovery | Home catalogues, search, title details and episodes | Source reviewed; provider metadata fallback tested; full UI workflow pending |
| Add-ons | Import compatible manifests, retrieve streams, filter duplicates, and fall back when metadata is incomplete | Resource URI and fallback regression suite passed |
| Account | Stremio credentials, browser-based Facebook sign-in, stored session restoration, add-on and library sync | Add-on sync resilience tests passed; live sign-in, Facebook callback and full library sync pending |
| My library | Save/remove titles, empty-state visibility, locally retained progress and Continue Watching | Empty/populated library and visibility regression suite passed; end-to-end resume pending |
| Direct playback | Open supported HTTP(S) media with the native player | Implemented; current live playback smoke test pending |
| Remote torrent playback | Use a reachable configured Stremio-compatible service | Implemented; current end-to-end server playback pending |
| On-device torrent playback | Embedded MonoTorrent engine, bounded cache and read-ahead | Implemented; dedicated torrent harnesses exist but were not rerun here; physical Xbox pending |
| Buffering and controls | Loading stage, elapsed time, measured or indeterminate progress; transport commands, and supported track/speed options | Player loading, command interop and UI structure regression suite passed; actual playback and rendered UI pending |
| Navigation | Controller-focused navigation, back action and effective-pixel layout | Implemented; physical Xbox controller and layout smoke tests pending |
| Diagnostics | Connection and playback status, technical diagnostics and startup failure logging | Implemented; complete device diagnostics workflow pending |

## Platform status

- **Windows x64:** Debug compile-only build previously passed; four core regression suites rerun successfully. Signed release installation and full visual/media smoke tests are not yet verified.
- **Xbox:** Targeted by the UWP app and controller-first design. The current source has not passed a physical Xbox hardware validation run.
- **Store:** Current listing availability, package certification, and supported-device claims are not verified here.

## Playback compatibility

A source must be reachable, authorised and supported by the available engine and native media decoder. Network throughput, media bitrate, storage and peer availability affect results. Open Stream does not guarantee that all sources will play or supply media itself.

See [Testing](testing.md) for test coverage and the hardware checklist, and [Known limitations](known-limitations.md) for compatibility boundaries.
