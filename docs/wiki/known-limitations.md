# Known limitations

Open Stream is actively developed. The following boundaries distinguish implemented features from verified compatibility.

| Area | Current limitation |
| --- | --- |
| Xbox release | Physical Xbox playback, live audio/subtitles and signed Release Native AOT package testing were owner-confirmed; certification and complete device/codec coverage remain outstanding |
| Sources and add-ons | Providers may be unreachable, return incomplete metadata, offer unsupported resources or have no matching streams |
| Remote playback | The default endpoint is deployment-specific and may require access to the developer's network; it is not a guaranteed public service |
| Remote source selection | Review found that the prepared-URL cache omits file-selection filters and tracker overrides; different episodes in the same multi-file torrent can reuse a prior URL. Its cache also lacks a size limit. Fix pending |
| Settings | Cache-size, local-files add-on and remote HTTPS controls currently persist preferences but do not wire them to runtime enforcement. Embedded storage limits are fixed by device |
| Watch history | Stremio resume positions are imported into the selected profile and merged with device progress. Uploading playback progress and watched-episode state is not implemented; legacy signed-out history stays separate |
| Torrent playback | Low peer throughput, unavailable pieces, cache limits or unsupported containers can cause stalls or failure; P2P can expose your IP and upload data |
| Media compatibility | Not all codecs, containers, audio tracks, subtitle formats or playback rates are supported on every device |
| Progress | Not all sources report a measurable buffer fraction; the app uses an indeterminate indicator when necessary |
| Account sync | Requires a reachable account service; individual provider failures can leave partial results or pending changes |
| UI verification | Current interface has regression coverage, but rendered Windows and Xbox layouts still require smoke testing |
| Architecture | MVVM migration is incremental; some runtime bindings and service orchestration remain in page code-behind |

For the latest recorded checks, see [Testing](testing.md). If a problem persists, follow [Troubleshooting](troubleshooting.md) and include the device, app version, relevant stage and error message. Remove sensitive account or provider information from anything you share.
