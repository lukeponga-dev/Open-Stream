# Architecture

## Composition and responsibility

```mermaid
flowchart TD
    App["App / PlaybackServices"] --> Shell["ShellPage / ContentFrame"]
    Shell --> Main["MainPage / MainViewModel"]
    Shell --> Details["DetailsPage"]
    Shell --> Downloads["DownloadsPage"]
    Shell --> Player["PlayerPage / PlayerViewModel"]
    Main --> Integrations["Account, add-on and settings services"]
    Details --> Integrations
    Player --> Coordinator["PlaybackCoordinator (per player scope)"]
    Coordinator --> Direct["DirectPlaybackEngine"]
    Coordinator --> Remote["RemotePlaybackEngine"]
    Coordinator --> Local["LocalTorrentEngine / LocalTorrentSession"]
    Direct --> Native["Native MediaPlaybackItem / MediaPlayer"]
    Remote --> Direct
    Local --> Native
```

`App` initialises application resources, records fatal diagnostics and owns the playback composition root. `ShellPage` hosts the content frame, manages the navigation rail and handles back/focus transitions. The rail is collapsed during playback.

`MainPage` coordinates discovery, search, account/provider settings and library workflows. Home publishes each catalogue shelf as it arrives, and search shows movie or series hits as soon as either catalogue returns. `DetailsPage` enriches metadata, selects episodes, requests progressive provider results and passes a playback request to `PlayerPage`. Movie details start stream discovery while metadata is still loading. `DownloadsPage` pairs a download server and manages its queue. The player owns native media events, cancellation, focus, custom transport controls and timers. MediaPlayerElement disables its built-in transport controls; the XAML chrome and PlayerViewModel expose seek/progress, replay, track options, speed and mute. PlayerPage.Audio and PlayerPage.Subtitles handle audio recovery and external subtitle discovery/rendering.

## MVVM migration

The migration is incremental; it is not a complete replacement of page code-behind.

| ViewModel | Current responsibility |
| --- | --- |
| `MainViewModel` | Stable child ViewModel instances for the cached main page |
| `HomeViewModel` | Featured title, metadata and description |
| `SearchViewModel` | Search query presentation |
| `LibraryViewModel` | Empty-state visibility derived from the refreshed item count |
| `SettingsViewModel` | Display hostname for the playback server |
| `PlayerViewModel` | Title, status, loading stage/detail/elapsed time, measured or indeterminate progress, seek state, labels and managed commands |
| `ViewModelBase` | Equality-guarded property change notifications |

`RelayCommand` and `AsyncRelayCommand` adapt managed actions; async commands guard against overlapping executions and report exceptions via their supplied callback. Not all MainPage service operations have migrated to commands or dependency injection.

### Native AOT and XAML boundary

- Prefer compiled `x:Bind` for scalar state. PlayerPage and MainPage's library notice use it to avoid runtime property discovery.
- Keep ViewModel instances stable and implement `INotifyPropertyChanged` for live OneWay/TwoWay updates. Marshal media/network callbacks to the UI dispatcher before updating bound state.
- The player uses routed Click handlers to invoke managed commands. Directly assigning the managed `RelayCommand` to native `Button.Command` caused a WinRT COM callable wrapper (`CCW`) cast exception. Do not reintroduce that binding without proving projection support.
- Populate native UI item collections directly where required instead of assuming managed collection marshalling works in Native AOT.
- MainPage still contains some runtime bindings and view-owned service orchestration; migrate them incrementally and verify at runtime.

## Playback engines

| Component | Responsibility |
| --- | --- |
| `PlaybackServices` | App-owned factory; creates a distinct player scope |
| `PlaybackCoordinator` | Coordinates remote resolution, probing and native item creation |
| `IPlaybackEngine` / `DirectPlaybackEngine` | Wraps a resolved media URI in a native playback item |
| `RemotePlaybackEngine` | Resolves a server-backed stream and checks the endpoint using a bounded HTTP range request |
| `LocalTorrentEngine` | Owns preparing and active local sessions; cleans up failed or cancelled startup |
| `LocalTorrentSession` | MonoTorrent peer/session handling, bounded cache and native/FFmpeg media creation |

Direct and remote engines are reused by the composition root. The local engine belongs to one player page; navigation or cancellation prevents stale preparation from replacing a newer source. Native media readiness and buffering are separate lifecycle states; only measured progress is displayed as a percentage.

See [Playback](playback.md) and [bounded torrent storage](../local-torrent-server.md).

## Branding and resources

Package.appxmanifest references scale-qualified PNG resources in the app Assets directory. The original cyan logo-only navy splash is provided at 100/125/150/200/400 percent; the former 1920x1080 presentation artwork is not part of the runtime splash resources. The shell uses the transparent OpenStreamMark PNG. Store artwork lives in docs/store-art and documentation screenshots live in docs/screenshots. Regenerate or edit visuals deliberately, then validate the resource families and deploy a fresh build. See [Setup and build](setup-build.md).

## Service layer and persistence

- `StremioAddonClient`: manifests, catalogues, metadata fallback and stream resources. Manifests are cached for 10 minutes. Catalogue, metadata, stream and subtitle responses share a separate cache: catalogues for 5 minutes, metadata for 20 minutes, and streams and subtitles for 2 minutes, with at most 80 resource entries. Explicit Home refresh clears that resource cache and leaves the manifest cache in place.
- `StremioAccountClient`: authentication, user retrieval, session restoration and remote account operations.
- `AccountAddonSync`: merges configured providers and pending removals; isolates individual manifest errors and honours cancellation.
- `AccountLibrarySync`: serialises sync operations, merges remote records and local pending revisions, acknowledges edits after upload.
- `StremioStreamingServiceClient`: server identification, configuration, torrent endpoint resolution, and a read-only `stats.json` check for torrents already downloaded on the server.
- `StreamingServerCache`: marks a stream only when the server reports that the whole torrent is downloaded.
- `DownloadServerClient` and `DownloadQueueService`: pair an HTTPS download server and manage its queue. Release builds require the `OpenStreamPremium` Store add-on; Debug builds skip that licence check.
- `StreamResolver`: source classification and playback support checks.
- `PrototypeSettings`: saved configuration, profile-scoped library/provider state, imported Stremio resume snapshots and local watch history; legacy device history remains separate.
- `DiagnosticsService`: bounded in-app diagnostics; startup failures are also recorded to `startup_crash.log`.
- `TvLayout`: responsive effective-pixel dimensions, insets and grid sizing.

Non-secret preferences and media state use local settings/files. Account-session secrets use Windows Credential Locker; the email and cached profile are handled separately. Account library sync retains pending changes when a remote acknowledgement is not received. Local torrent payload is temporary and session-scoped.
