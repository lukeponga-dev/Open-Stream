# Frequently asked questions

## Is Open Stream an official Stremio app?

No. It is an independent Kiwi Cloud client compatible with certain Stremio account and add-on interfaces.

## Does Open Stream provide movies or TV shows?

No. It displays information and streams supplied by compatible configured providers. Only access content you have permission to view.

## Do I need a Stremio account?

No separate Open Stream account is required. Stremio sign-in is used for account synchronisation; compatible providers can also be configured manually.

## Do I need a playback server?

Not for supported direct HTTP(S) media. Torrent sources can use a reachable compatible remote server or the embedded on-device engine. Open Stream's default server is a small public server operated by Kiwi Cloud; it is best-effort and may be slow or unavailable, in which case on-device playback or your own server are the alternatives.

## What does RD+ mean on a stream card?

RD+ means the add-on labelled that source with RD+, or the configured playback server already holds the complete torrent. A partial server download is not marked. The mark does not start playback by itself.

## Why is my stream buffering?

Source preparation, available peers, network throughput, media bitrate, server availability and decoder support all affect playback. The player shows a real buffer percentage when available and an indeterminate indicator otherwise. See [Playback](playback.md) and [Troubleshooting](troubleshooting.md).

## How do I change audio or subtitles?

During playback, use Gamepad Y or CC to open subtitle options, or the gear to open audio and speed. Select an available track or supported speed. If eligible HTTP(S) media has silent audio, try Fix silent audio (compatibility mode). Use B or Close to return.

## Where is my saved library?

Open **My library**. Save titles from their details pages. If signed in, use **Sync account** to refresh library changes. Continue Watching combines imported Stremio resume positions with the selected profile's local progress. Playback progress is not yet uploaded. Switch profiles from the Profile page; legacy device history remains available when signed out.

## Which Xbox versions are supported?

Xbox is an intended target. Physical Xbox playback and signed Release Native AOT package testing were owner-confirmed; broader device compatibility still requires verification; see [known limitations](known-limitations.md). Do not assume that Debug compilation proves a particular console works.

## Is the project open source?

The project code uses GPL-3.0-only. See the [license](../../LICENSE.txt) and [contribution guide](contributing.md).
