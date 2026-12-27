# Torrent playback on Xbox

Open Stream supports an embedded MonoTorrent engine on Windows and Xbox. Fresh settings select Kiwi Cloud's public remote server defined in `PrototypeSettings.DefaultStreamingServiceUrl` — a small self-hosted server, provided free on a best-effort basis with limited bandwidth; local torrent playback is opt-in. Choose **Settings > Playback server > Play on this device** to use the embedded engine. A saved custom address stays available until you choose **Forget server**. Choose **Use remote server** to test and activate an address. Xbox does not automatically test the remote server on startup. Supported direct video URLs bypass both torrent paths. See the [playback guide](wiki/playback.md) for mode selection and failure behaviour.

Choose a torrent you have permission to access. The player shows peer count and download speed during preparation. It uses the requested file index or selects the largest matching video when the index is absent or negative. Press B to cancel. Leave the player to stop the session and remove its temporary files. The engine can upload pieces and expose your IP to peers. It runs inside the app and provides no listening HTTP endpoint for other devices.

The torrent profiles set peer connection limits of 24 for Data saver, 70 for Balanced and 100 for Fast start. These limits do not cap data usage. Allow free space for the selected video. If the source stalls, try another authorised source with active seeders. A remote server remains an option for restricted networks.

## Buffering

The player reads contiguous video data before opening the native decoder. The loading screen displays the title, stage, elapsed time, current measured progress or an indeterminate progress indicator if no measurement is available. If playback fails, the same card shows actionable details and retains Back to sources. It keeps reading ahead while the decoder consumes data. A seek outside the buffered range redirects the reader. The status shows bytes ahead of the decoder, peer count and download speed.

| Torrent profile | Initial buffer | Read-ahead capacity |
| --- | ---: | ---: |
| Balanced | 2 MiB | 32 MiB |
| Fast start | 2 MiB | 24 MiB |
| Data saver | 1 MiB | 16 MiB |

Try Balanced if playback stalls soon after opening. Fast start reduces the initial wait on a reliable connection. If the download rate remains below the video bitrate, choose a smaller encode or a better-seeded source.

Run the offline checks from the repository root with **dotnet run --project tests/TorrentBuffer**. The test builds a synthetic local torrent, checks reads across the buffer boundary and exercises cancellation and seeking with an artificially stalled stream. It does not test public swarms or Xbox decoding.

On Windows, run **dotnet run --project tests/TorrentDecoder** for an offline MP4 playback test. To exercise Matroska, pass a local MKV fixture at least nine seconds long with **dotnet run --project tests/TorrentDecoder -- sample.mkv**. Both paths check playback through MonoTorrent and Windows MediaPlayer, downloading media over a real loopback P2P connection into the bounded cache.

If opening fails, capture the complete error including the container, stage and any read offset or storage error. A generic I/O error alone cannot identify an unsupported codec.

## Xbox verification

1. On an Xbox test installation, choose local playback and shut down the companion PC.
2. Use an authorised seeded H.264/AAC MP4. Verify metadata, playback, forward and backward seeking, and cancellation while buffering.
3. Try a multi-file source with a specific file index. Check that the expected episode plays.
4. Return to the sources list and check that peer activity stops. Relaunch and verify the playback mode persists.
5. Activate a remote server, verify it works, then switch back to local playback.

## Optional Windows companion

Open Stream already supports Stremio-compatible torrent endpoints. Run the companion on a trusted Windows PC with Docker Desktop in Linux container mode. From the repository root:

```powershell
.\Start-TorrentServer.ps1
```

For Xbox, pass the PC's actual private LAN IPv4 address as `-BindAddress` and configure Open Stream's streaming service URL to `http://<PC-IP>:11346/`. Keep the PC running. Allow access only from trusted local devices; do not forward this port to the internet. The server has no app-level authentication. Windows UWP loopback restrictions may require using a separate LAN host instead of localhost.

Use the existing settings connection test (`/settings`) before playback. Direct HTTPS streams remain unchanged. Only stream content you have permission to access. Torrent traffic may include uploads to peers. Stop the companion with Ctrl+C. This is a companion service, not an embedded Xbox torrent engine. The upstream image and playback compatibility must be verified before release.

## Engine lifecycle

`PlaybackServices` creates a `PlaybackCoordinator` per player, with a distinct `LocalTorrentEngine`. The engine exposes its preparing session for diagnostics and publishes the active session only after successful startup and cancellation checks. Partially prepared sessions are closed on failure or cancellation. Returning from playback releases the active torrent and temporary media data.

## Embedded P2P storage and startup

Local playback uses a session-private `BoundedTorrentPieceWriter`, mapped to 1 MiB pages in the app temporary directory. The payload reservation is capped at 128 MiB on Xbox or 2 GiB on Windows desktop (metadata and filesystem overhead are outside this budget). `WindowedTorrentStream` limits piece requests to a 64 MiB Xbox playback window or 1792 MiB desktop playback window plus a guard piece. The first two and last two pieces are also retained for decoder index probes; the header has one extra guard piece. Xbox uses a smaller primary window for large torrent pieces to stay within its cap. When playback or a seek crosses the window boundary, the manager is stopped, old pages removed, verification state reset and the picker restarted for the new window. Non-private torrents reuse known connected peers where possible. This avoids full-file preallocation and stale verified pieces; backward seeks outside the window can require redownloading, and reconnecting can introduce buffering. Cache data is deleted when the session closes; abandoned GUID-named directories older than one day are cleaned once per process. The Windows peer-to-peer tests verify window transitions and seek accuracy; real Xbox playback remains to be validated.

Playback no longer waits for the last piece to start. Balanced startup primes 2 MiB with 32 MiB RAM read-ahead; Fast start uses 2/24 MiB and Data saver 1/16 MiB. The native player handles buffering and automatic resume without a second mandatory compressed-byte refill threshold. Desktop reserves at most 2 GiB for media payload; Xbox retains the 128 MiB limit until hardware quota testing. Per-torrent and engine peer connection limits now match, DHT and peer exchange are enabled, stale requests time out earlier, and the overlay reports connected seeders separately from download rate. DHT discovery respects the library's announce rate limit and private torrents. Recoverable short reads undergo cancellable retries; disk-full and quota failures are surfaced instead of retried. FFmpegInteropX continues using a seekable stream for MKV/AVI/WebM/TS. Test only authorised media; low swarm throughput can still stall playback.

Desktop test: `dotnet run --project tests/TorrentBuffer/TorrentBuffer.csproj` checks actual MonoTorrent hashing/streaming through the bounded writer, range reads, capacity, retries, partial startup and cancellation. On 27 December 2026, TorrentBuffer completed its bounded-writer checks but exposed an open cleanup-time `ObjectDisposedException`; TorrentDecoder passed again by opening, playing and seeking an MP4 over loopback P2P. Physical Xbox playback and live audio/subtitle compatibility were separately confirmed by the owner; public swarm and optional MKV decoder coverage remain outstanding.
