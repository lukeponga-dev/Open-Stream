# Microsoft Store listing - Open Stream

> Draft only. Confirm each described feature against the signed release candidate before publishing. Windows x64 Debug compilation is not evidence of Xbox hardware or Store certification.

## Product details

**Product name**  
Open Stream

**Publisher**  
Kiwi Cloud

**Platform**  
Windows and Xbox

**Category**  
Entertainment

**Support contact**  
contact@kiwicloud.onmicrosoft.com

**Privacy policy**  
Publish `PRIVACY.md` at a public HTTPS address, then enter that address in Partner Center. The repository website is the intended public home for this policy.

## Short description

Discover movies and TV, explore your compatible providers, and continue watching on Windows and Xbox.

## Long description

Open Stream is an independent media discovery and playback app made for the big screen. Browse movies and TV, search for something specific, explore title details, and choose the season or episode you want to watch.

Sign in with your existing Stremio account to synchronise compatible configured add-ons and library titles, then compare the streams they make available. Open Stream presents results as they arrive, filters duplicates, and shows available stream-quality information.

Designed for the living room, Open Stream has controller-friendly navigation, horizontal content rails, custom playback controls over native media playback, watch progress, and a Continue Watching row to help you return to unfinished titles.

### Features

- Browse movie and TV catalogues and discover new titles.
- Search titles, read details, and select seasons and episodes.
- Use compatible third-party add-ons that you configure.
- Sign in with an existing Stremio account and synchronise configured add-ons and library titles.
- Compare available streams, including quality information where supplied. Cards marked RD+ have an add-on label that contains RD+, or a torrent the playback server already holds in full.
- Continue watching from saved progress.
- Queue a direct HTTPS source on a paired download server. Release builds require the Open Stream Premium add-on.
- Navigate comfortably with a controller on Windows and Xbox.
- Choose a compatible remote playback service or on-device playback for supported sources.
- See loading status, available buffer progress and playback error details.
- Adjust available audio, subtitle and playback-speed options.

Open Stream is an independent media client and is not affiliated with, endorsed by, or an official application of Stremio. It does not host or supply content. Availability depends on the providers you configure, your network connection, and supported playback formats. Only access content you are authorised to view.

## Search terms

movies, television, TV, media player, streaming, discovery, controller, Xbox, Stremio, add-ons

## Screenshot set

Use the following existing captures as references only. Re-capture the redesigned loading screen, playback options and populated/empty library from the signed release candidate; confirm that all screenshots accurately represent the submitted build and do not expose personal information.

| Suggested order | Source file | Caption |
| --- | --- | --- |
| 1 | `docs/screenshots/homepage.png` | Discover movies and TV from a controller-first home screen. |
| 2 | `docs/screenshots/Discoverpage.png` | Explore a catalogue and find your next watch. |
| 3 | `docs/screenshots/Detailspage.png` | View title details and select an episode. |
| 4 | `docs/screenshots/playerpage1.png` | Watch supported streams in the native player. |
| 5 | `docs/screenshots/addonspage.png` | Connect compatible providers through your existing account. |
| 6 | `docs/screenshots/librarypage.png` | Return to your saved library and Continue Watching. |

## Submission checks

- [ ] Replace the privacy-policy placeholder with its final public HTTPS URL.
- [ ] Confirm the screenshot dimensions and upload formats meet the Partner Center fields selected for Windows and Xbox.
- [ ] Review every screenshot using the release candidate; remove account details, personal media history, and any sensitive diagnostic information.
- [ ] Confirm that all described features, especially playback and Xbox behaviour, have passed [release testing](wiki/testing.md), including remote-server reachability on the test network and offline browsing.
- [ ] Review GPL-3.0-only licensing, corresponding-source obligations, third-party notices, and Store distribution terms before publication.
- [ ] Use the publisher identity **Kiwi Cloud** consistently in Partner Center and the package manifest.
- [ ] Review the Store age-rating and content declarations against the actual submitted package and connected third-party services.
