# Known limitations

Open Stream is actively developed. The following boundaries distinguish implemented features from verified compatibility.

| Area | Current limitation |
| --- | --- |
| Xbox release | Physical Xbox playback, live audio/subtitles and signed Release Native AOT package testing were owner-confirmed; certification and complete device/codec coverage remain outstanding |
| Sources and add-ons | Providers may be unreachable, return incomplete metadata, offer unsupported resources or have no matching streams. RD+ marks a complete server torrent or an add-on label that contains RD+; a partial download stays unmarked |
| Downloads | Direct HTTPS sources only. Release builds require the Open Stream Premium Store add-on. The paired server keeps its own queue, shared by profiles that use that server |
| Remote playback | The default endpoint is Kiwi Cloud's public server: a single small self-hosted machine with limited bandwidth and no uptime guarantee. Remote playback degrades or fails when it is busy or offline; on-device playback and user-supplied servers are unaffected |
| Watch history | Stremio resume positions are imported into the selected profile and merged with device progress. Uploading playback progress and watched-episode state is not implemented; legacy signed-out history stays separate |
| Torrent playback | Low peer throughput, unavailable pieces, cache limits or unsupported containers can cause stalls or failure; P2P can expose your IP and upload data. A 27 December TorrentBuffer rerun exposed an open cleanup-time cancellation disposal exception after bounded-writer checks passed |
| Media compatibility | Not all codecs, containers, audio tracks, subtitle formats or playback rates are supported on every device |
| Progress | Not all sources report a measurable buffer fraction; the app uses an indeterminate indicator when necessary |
| Account sync | Requires a reachable account service; individual provider failures can leave partial results or pending changes |
| UI verification | Current interface has regression coverage, but rendered Windows and Xbox layouts still require smoke testing. The 2 January 2027 TV layout, loading and RD+ changes are not covered by the 27 December verification record |
| Architecture | MVVM migration is incremental; some runtime bindings and service orchestration remain in page code-behind |

For the latest recorded checks, see [Testing](testing.md). If a problem persists, follow [Troubleshooting](troubleshooting.md) and include the device, app version, relevant stage and error message. Remove sensitive account or provider information from anything you share.
