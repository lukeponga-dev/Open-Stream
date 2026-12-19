# Open Stream developer wiki

This is the repository's engineering documentation for the Windows and Xbox UWP client. It describes implemented behaviour and distinguishes compile/regression checks from hardware and release validation.

| Guide | Use it for |
| --- | --- |
| [Overview](overview.md) | Product scope and repository map |
| [Setup and build](setup-build.md) | Tooling, local build, deployment and packaging |
| [Architecture](architecture.md) | MVVM, native UI boundary, playback engines and data flow |
| [Account and add-on integration](stremio-integration.md) | Authentication, metadata fallback, provider and library sync |
| [Playback guide](playback.md) | Playback modes, startup, buffering, controls and errors |
| [Controller navigation](controller-navigation.md) | Focus, overlays and return navigation |
| [Testing and release verification](testing.md) | Regression commands, Windows/Xbox checks and release gates |
| [Troubleshooting](troubleshooting.md) | Diagnosing UI, account, provider and playback failures |
| [Contributing](contributing.md) | Engineering conventions and documentation maintenance |

Related documents: [root README](../../README.md), [embedded torrent engine](../local-torrent-server.md), [Store listing draft](../store-listing.md) and [privacy policy](../../PRIVACY.md).

**Maintenance:** Kiwi Cloud maintains these pages with the application source. Update the affected guide whenever implementation, configuration, testing or user-facing behaviour changes.
