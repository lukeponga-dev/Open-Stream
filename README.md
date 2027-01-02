# Open Stream

[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](https://www.gnu.org/licenses/gpl-3.0)

**Entertainment, built for the big screen.**

Open Stream is an independent native media discovery and playback client for Windows and Xbox, developed by Kiwi Cloud. It brings compatible providers together in a controller-first interface designed for the living room.

## Install Open Stream

[Installation guide](docs/wiki/installation.md) | [Check Microsoft Store availability](https://apps.microsoft.com/detail/9MTFZRW9BB6L) | [GitHub Releases](https://github.com/lukeponga-dev/Open-Stream/releases) | [Screenshots](docs/wiki/screenshots.md)

Use the [release checklist](RELEASE_CHECKLIST.md) to record candidate validation before Store submission.

On 27 December 2026, the Windows x64 Debug project built successfully. Four portable regression harnesses and the Windows loopback P2P decoder harness passed; the TorrentBuffer harness exposed a cleanup-time `CancellationTokenSource` disposal exception that remains open. The project owner previously confirmed physical Xbox playback, live audio/subtitle compatibility and signed Release Native AOT package testing. The latest Playback Lab URL change still needs a fresh in-app check; Store certification remains pending. See the [feature validation matrix](docs/wiki/features.md).

## Features

- Browse movie and television catalogues, search titles, explore details, and select seasons and episodes. Home shelves and search hits appear as each provider returns.
- Discover streams from configured compatible add-ons, with progressive results, duplicate filtering and quality information where supplied. Stream cards show RD+ when an add-on label contains RD+, or when the playback server already holds the complete torrent.
- Queue a direct HTTPS source from a title's stream card on Downloads after pairing a download server. Release builds require the Open Stream Premium Store add-on; Debug builds can exercise the page without that licence.
- Sign in with an existing Stremio account, switch to an available profile using its PIN when required, and synchronise that profile's add-ons and library.
- Save titles, resume unfinished media with Continue Watching, and import signed-in Stremio resume positions while retaining newer local playback progress.
- Play directly accessible media, use a Stremio-compatible remote playback server, or select the embedded on-device torrent engine.
- See the current playback preparation stage, genuine buffer measurements where available, elapsed time and actionable failures.
- Use controller-first custom playback controls (play/pause, seek, replay, subtitles, audio, speed and mute) over the Windows native media pipeline; recover missing audio-track selections and try stereo compatibility audio for supported HTTP(S) sources.

Open Stream does not host or supply content. Only access media you are authorised to view.

## Developer getting started

1. Install Visual Studio with UWP development tools, the .NET 10 SDK and Windows SDK 10.0.26100.0.
2. Open `Open Stream.slnx`, select **Debug | x64**, restore packages and build.
3. Press F5 to deploy and debug on Windows.
4. In **Profile**, sign in to Stremio or use the official sign-up link. Alternatively, configure compatible providers manually.
5. In **Settings > Playback server**, choose the playback mode appropriate for your network.

For a compile-only check, use Visual Studio Developer PowerShell from the repository root:

```powershell
msbuild "Open Stream\Open Stream.csproj" /restore /p:Configuration=Debug /p:Platform=x64 /p:AppxPackageSigningEnabled=false /p:GenerateAppxPackageOnBuild=false
```

This does not produce or validate a signed Store package. See [Setup and build](docs/wiki/setup-build.md) for deployment and release requirements.

## Playback modes

| Mode | Behaviour |
| --- | --- |
| Direct media | Supported HTTP(S) media URLs open directly in the native player. |
| Remote server | Torrent sources are resolved through the configured Stremio-compatible server, probed, then opened by the native player. |
| On-device torrent | An embedded MonoTorrent engine retrieves authorised media using bounded storage and read-ahead; no companion server is required. |

Fresh settings select Kiwi Cloud's public streaming server (defined by `PrototypeSettings.DefaultStreamingServiceUrl`), a small self-hosted server provided free for Open Stream users. It is a best-effort service with limited bandwidth and no uptime guarantee; see [PRIVACY.md](PRIVACY.md) for what it receives. You can replace it with your own server at any time. Xbox does not automatically connect to it at launch. Select **Use remote server** to test and activate an address, **Play on this device** for local torrent playback, or **Forget server** to remove a saved address. Direct media is independent of the selected torrent mode.

See [Playback guide](docs/wiki/playback.md) and [Torrent playback architecture](docs/local-torrent-server.md).

## Technology

| Component | Technology |
| --- | --- |
| Application | C# / .NET 10 / UWP XAML |
| SDK | Windows SDK 10.0.26100.0 |
| Native media | Windows MediaPlayer, MediaPlayerElement, FFmpegInteropX.UWP |
| Embedded torrent engine | MonoTorrent |
| Presentation | Incremental MVVM, compiled XAML bindings on migrated player/library fields |
| Packaging | MSIX/AppX; Native AOT configured |
| Architectures | x86, x64, ARM64 (configured; compatibility requires validation) |

## Repository structure

```text
Open Stream.slnx
Open Stream/
  App.xaml(.cs)           Application and playback composition root
  ShellPage.xaml(.cs)     Navigation rail and content frame
  MainPage.xaml(.cs)      Home, discovery, library, account and settings
  DetailsPage.xaml(.cs)   Title and episode metadata, stream selection
  PlayerPage.xaml(.cs)    Native media integration and playback UI
  Views/DownloadsPage.xaml(.cs)  Paired download-server queue and playback
  ViewModels/            Observable section and playback state
  Commands/              Managed command helpers
  Services/              Providers, accounts, persistence and diagnostics
    Playback/            Direct, remote and local engine coordination
  Controls/              Reusable UI components
  Styles/                Design tokens
  Models/                Data contracts
  Assets/                Runtime resources and scale-qualified package artwork
  Package.appxmanifest   Package identity and capabilities
tests/                   Executable regression checks
docs/screenshots/        Historical Windows reference screenshots
docs/wiki/               User/developer guides and Wiki source
tools/generate_assets.py Reproducible package icon generator
```

The MVVM migration is incremental: core playback state and section presentation are separated, while native UI lifecycle, focus and some service orchestration remain in page code-behind. See [Architecture](docs/wiki/architecture.md).

## Verification and project status

On 27 December 2026, the Windows x64 Debug project built and AddonClient, AddonSync, LibraryState, PlayerLoading and TorrentDecoder completed successfully. The TorrentBuffer harness reached its bounded-writer checks but then threw a cleanup-time `ObjectDisposedException` in MonoTorrent `StoppingMode`, so its latest rerun is marked open. The Windows decoder harness opened, played, sought and finished a synthetic MP4 transferred over loopback P2P. These automated results do not establish all codec or device compatibility. The project owner separately confirmed physical Xbox playback, live audio and subtitles, and signed Release Native AOT package testing. The updated Playback Lab default URL still requires a fresh in-app test. Later Continue Watching, TV layout, catalogue-loading, RD+ and Downloads changes are outside that 27 December record.

Run the portable checks from the repository root:

```powershell
dotnet run --project tests/AddonClient/AddonClient.csproj
dotnet run --project tests/AddonSync/AddonSync.csproj
dotnet run --project tests/LibraryState/LibraryState.csproj
dotnet run --project tests/PlayerLoading/PlayerLoading.csproj
dotnet run --project tests/ContinueWatching/ContinueWatching.csproj
dotnet run --project tests/AccountStorage/AccountStorage.csproj
```

Offline torrent checks (TorrentDecoder uses Windows media APIs and a local loopback peer; no public swarm or external media is required):

```powershell
dotnet run --project tests/TorrentBuffer/TorrentBuffer.csproj
dotnet run --project tests/TorrentDecoder/TorrentDecoder.csproj
```

See [Testing and release verification](docs/wiki/testing.md) for torrent checks, Windows and Xbox smoke tests, and release gates. Physical Xbox playback and signed Release Native AOT package testing were owner-confirmed; Microsoft Store certification remains pending.

## Documentation

- [Open Stream documentation](docs/wiki/README.md) - user and developer guides.
- [Getting started](docs/wiki/getting-started.md) - everyday setup and playback.
- [Features](docs/wiki/features.md) and [known limitations](docs/wiki/known-limitations.md).
- [FAQ](docs/wiki/faq.md) and [add-ons](docs/wiki/add-ons.md).
- [Architecture](docs/wiki/architecture.md)
- [Setup and build](docs/wiki/setup-build.md)
- [Account and add-on integration](docs/wiki/stremio-integration.md)
- [Controller navigation](docs/wiki/controller-navigation.md)
- [Troubleshooting](docs/wiki/troubleshooting.md)
- [Store listing draft](docs/store-listing.md)
- [Privacy policy](PRIVACY.md)

## Publisher and licensing

Developed by Kiwi Cloud.

Open Stream is not affiliated with, endorsed by, or an official application of Stremio.

Open Stream project code is licensed under the [GNU General Public License, version 3](LICENSE.txt) (**GPL-3.0-only**). Copyright (C) 2026 Kiwi Cloud. See [NOTICE.md](NOTICE.md) for the project copyright and warranty notice. Third-party components and assets retain their respective license terms.
