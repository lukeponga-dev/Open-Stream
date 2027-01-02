# Open Stream documentation

Welcome to Open Stream, an independent media discovery and playback app by Kiwi Cloud for Windows and Xbox. Start with the user guides if you want to watch media, or use the developer guides to build and contribute.

## Install Open Stream

**[Installation guide](installation.md)** · [Check Microsoft Store availability](https://apps.microsoft.com/detail/9MTFZRW9BB6L) | [GitHub Releases](https://github.com/lukeponga-dev/Open-Stream/releases)

New here? Follow [Getting started](getting-started.md) after installation.

**Current verification (27 December 2026):** The Windows x64 Debug project built successfully. AddonClient, AddonSync, LibraryState, PlayerLoading and TorrentDecoder passed; TorrentBuffer exposed an open cleanup-time `CancellationTokenSource` disposal exception after its bounded-writer checks. The project owner previously confirmed physical Xbox playback, live audio/subtitle compatibility and signed Release Native AOT package testing. A fresh in-app check of the updated Playback Lab URL remains due. Store certification is pending. Later Continue Watching, TV layout, catalogue-loading, RD+ and Downloads changes are outside that 27 December record. [View the full testing record](testing.md).

![Open Stream home screen reference](../screenshots/homepage.png)

*Earlier Windows development screenshot; not a verified Xbox capture. [View more screenshots](screenshots.md).*

## User guides

| Guide | What you will learn |
| --- | --- |
| [Installation](installation.md) | Windows and Xbox installation paths and availability |
| [Screenshots](screenshots.md) | Reference images from the development interface |
| [Getting started](getting-started.md) | Set up the app, sign in, browse and play your first title |
| [Features](features.md) | What the app currently provides |
| [Add-ons and accounts](add-ons.md) | Configure compatible providers and synchronise your library |
| [Playback](playback.md) | Choose a playback mode, understand buffering and use controls |
| [Downloads server](../../tools/downloads/README.md) | Pair a private download server and queue a direct HTTPS source |
| [Continue Watching](continue-watching.md) | Resume titles, manage the row and understand saved progress |
| [Troubleshooting](troubleshooting.md) | Resolve common playback, account and interface problems |
| [FAQ](faq.md) | Answers to frequently asked questions |
| [Known limitations](known-limitations.md) | Compatibility and testing boundaries |

## Developer guides

| Guide | What you will learn |
| --- | --- |
| [Overview](overview.md) | Product scope and repository map |
| [Architecture](architecture.md) | MVVM, native UI boundary and playback engines |
| [Building from source](setup-build.md) | Tooling, local build, deployment and packaging |
| [Stremio integration](stremio-integration.md) | Resource requests, metadata fallback and account sync |
| [Controller navigation](controller-navigation.md) | Focus, overlays and return navigation |
| [Testing](testing.md) | Regression checks, hardware tests and release gates |
| [Contributing](contributing.md) | Engineering conventions and licensing |

Related: [project README](../../README.md), [local torrent engine](../local-torrent-server.md), [privacy policy](../../PRIVACY.md) and [license](../../LICENSE.txt).

Open Stream does not supply or host content. Use media you are authorised to access. Features depend on provider, network, decoder and device support; see [known limitations](known-limitations.md).

**Maintained by Kiwi Cloud.** These Markdown files are the documentation source of truth. Update them with the application and republish the Wiki when appropriate.
