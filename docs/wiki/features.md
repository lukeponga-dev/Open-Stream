# Features and validation status

The following matrix reflects the working tree reviewed on 27 December 2026, based on commit 6717f98 and subsequent local branding, cleanup and verification changes. Automated checks cover specific behaviors; they do not establish complete device compatibility. Later Continue Watching, TV layout, catalogue-loading, RD+ and Downloads changes are described below; they are not covered by that 27 December evidence.

| Feature | Implemented behavior | Latest recorded evidence |
| --- | --- | --- |
| Discovery | Home catalogues appear as each provider returns; search shows movie or series hits as they arrive; title details and episodes reuse cached metadata | Source reviewed; provider metadata fallback tested; full UI workflow pending |
| Add-ons | Import compatible manifests, retrieve streams, filter duplicates, and fall back when metadata is incomplete. Stream cards show RD+ when the add-on name, title, description or filename contains RD+, or when the playback server reports that the whole torrent is downloaded. A bare RD mark and a partial server download stay unmarked | Resource URI and fallback regression suite passed; AddonClient also checks RD+ labels and complete versus partial server downloads |
| Account | Stremio credentials, browser-based Facebook sign-in, stored session restoration, add-on and library sync | Add-on sync resilience tests passed; live sign-in, Facebook callback and full library sync pending |
| My library | Save/remove titles, empty-state visibility, profile-scoped local progress, imported Stremio resume positions and Continue Watching | Empty/populated library and visibility regression suite passed; end-to-end resume pending |
| Direct playback | Open supported HTTP(S) media with the native player | Implemented; authorised hosted HTTPS playback and seeking confirmed by owner; updated Playback Lab default requires in-app retest |
| Downloads | Pair an HTTPS download server and queue a direct HTTPS source from a stream card. Release builds require the Open Stream Premium Store add-on; Debug builds skip that check | Implemented; Store licence, server pairing and device playback are not recorded here |
| Remote torrent playback | Use a reachable configured Stremio-compatible service | Implemented; current end-to-end server playback pending |
| On-device torrent playback | Embedded MonoTorrent engine, bounded cache and read-ahead | TorrentDecoder passed; synthetic MP4 loopback playback and seeking verified on Windows. TorrentBuffer passed bounded-writer checks but the 27 December rerun exposed an open cleanup-time cancellation disposal exception; physical Xbox playback confirmed by owner; public swarm coverage remains limited |
| Buffering and controls | Loading stage, elapsed time, measured or indeterminate progress; custom transport chrome, seek/play/pause/replay, supported track/speed controls and mute | PlayerLoading passed; Windows loopback decoder playback passed; live audio and subtitle compatibility confirmed by owner; complete rendered UI coverage remains limited |
| Branding | Cyan Open Stream icon, navy logo-only native UWP splash and scale/target-size assets | PNG dimensions and source hash checked after restoration; rebuilt application launch pending |
| Navigation | Controller-focused navigation, back action and effective-pixel layout. Details opens with Play focused; Y jumps to the stream shelf. The desktop rail shrinks, then scrolls, on a short window | Physical Xbox playback confirmed by owner; detailed controller/layout evidence not recorded here |
| Diagnostics | Connection and playback status, technical diagnostics and startup failure logging | Implemented; complete device diagnostics workflow pending |

## Platform status

- **Windows x64:** Debug project build passed on 27 December. Four portable harnesses and TorrentDecoder passed; TorrentBuffer found an open cleanup exception after completing its bounded-writer checks. Signed Release Native AOT package testing was confirmed by owner. A fresh in-app smoke test is needed after the latest Playback Lab change. Later Continue Watching, layout, loading, RD+ and Downloads changes are outside that record.
- **Xbox:** Targeted by the UWP app and controller-first design. Physical Xbox playback confirmed by owner; exact console, OS and package details are not recorded here.
- **Store:** Current listing availability, package certification, and supported-device claims are not verified here.

## Playback compatibility

A source must be reachable, authorised and supported by the available engine and native media decoder. Network throughput, media bitrate, storage and peer availability affect results. Open Stream does not guarantee that all sources will play or supply media itself.

See [Testing](testing.md) for test coverage and the hardware checklist, and [Known limitations](known-limitations.md) for compatibility boundaries.
