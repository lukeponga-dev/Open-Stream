# Overview

Open Stream is a controller-first media discovery and playback client for Windows and Xbox. It targets `net10.0-windows10.0.26100.0` using C# and UWP/XAML.

Users can browse and search catalogues, inspect title details and episodes, save titles, discover compatible streams, and resume locally saved viewing progress. An existing Stremio account can be used to restore and synchronise add-ons and library titles. Open Stream is independent of Stremio and does not host or supply content.

## Application areas

| Area | Responsibility |
| --- | --- |
| Home | Featured titles, catalogues and Continue Watching |
| Discover/search | Browse categories and search titles |
| My library | Saved titles; empty-state notice only when no titles are present |
| Add-ons/profile | Provider configuration, account sign-in and sync |
| Settings | Playback server and torrent profile selection, diagnostics access |
| Details | Title metadata, seasons, episodes and stream candidates, including RD+ marks |
| Downloads | Paired download-server queue for direct HTTPS sources |
| Player | Native playback, loading status, errors, tracks and speed |

## Repository map

- `Open Stream.slnx`: solution entry point.
- `Open Stream/`: UWP project, including pages, assets and manifest.
- `Open Stream/Views/DownloadsPage`: download-server pairing and queue.
- `ViewModels/` and `Commands/`: incremental MVVM and command helpers.
- `Services/` and `Services/Playback/`: integrations, persistence, diagnostics and playback engines.
- `Controls/`, `Styles/` and `Models/`: reusable UI, themes and contracts.
- `tests/`: executable regression projects.
- `docs/`: engineering and Store documentation.

See [Architecture](architecture.md) for implementation details, [Playback](playback.md) for available modes and [Testing](testing.md) for verified status. Availability depends on the selected provider, network and supported media formats. Physical Xbox playback and signed Release Native AOT package testing were confirmed by the owner; Store certification remains pending.
