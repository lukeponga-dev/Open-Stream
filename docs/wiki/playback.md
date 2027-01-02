# Playback guide

For saved positions, completion rules and Home screen actions, see [Continue Watching](continue-watching.md).

## Choose a playback mode

Open **Settings > Playback server**.

| Mode | Selection | What happens |
| --- | --- | --- |
| Direct HTTP(S) | Select a supported direct source | Native player opens the direct media URI independently of torrent settings |
| Remote torrent | **Use remote server** | Resolve via the configured compatible service, then probe and open its media URL |
| Embedded torrent | **Play on this device** | Retrieve authorised media directly using the session-scoped MonoTorrent engine |

While a title is loading streams, Open Stream reads the configured server's `stats.json` and marks a card **RD+** only when that server reports the whole torrent as downloaded. A partial download stays unmarked, and a failed stats check does not block stream discovery. Add-on labels that contain `RD+` are marked the same way; a bare `RD` mark is not.

Fresh settings use Kiwi Cloud's public HTTPS endpoint in `PrototypeSettings.DefaultStreamingServiceUrl`. It is a small self-hosted server (a Raspberry Pi exposed through Tailscale Funnel), provided free for Open Stream users on a best-effort basis: bandwidth is limited and availability is not guaranteed. The privacy policy discloses what the server receives. Users can substitute their own server or use on-device playback instead. On Xbox the saved remote address is not automatically tested at startup; use the connection action. Windows attempts the saved server check without blocking browsing. **Forget server** clears the saved address; selecting local playback preserves the address for later use. Use a trusted service.

## Loading and buffering

The player displays the current title, preparation stage, elapsed time, progress and supporting details. Typical stages include connecting to the source, preparing a remote stream or local torrent, checking the video source, opening native media and buffering video.

- A genuine measured initial buffer or native buffer fraction is shown as a percentage. When progress cannot be measured, the indicator is indeterminate rather than a fabricated estimate.
- During local preparation, available diagnostics can include connected peers/seeders, download rate and buffered data.
- The custom transport controls are hidden while the initial loading surface is active; **Back to sources** or Gamepad B cancels or leaves the current navigation.
- Rebuffering after media has opened shows only a compact, non-interactive spinner over the video. The loading card, controller focus and transport controls are not reset; the native player resumes when data is available.
- If preparation or decoding fails, the card reports the reason and offers the existing back action. Diagnostics retain technical context.

Current timing limits include a 60-second preparation deadline for remote/direct requests, up to five minutes for local preparation, a separate native-open timeout (30 seconds for remote/direct, two minutes for local), and a 15-second server media-probe timeout. These are implementation limits, not a promise that a source will open.

## Playback controls

During normal playback, use the custom controller-first transport chrome: play/pause or replay, rewind/forward 10 seconds, seek slider, CC, gear/options and mute. A/Enter or Up/Down reveals hidden controls; LB/RB skips 10 seconds and LT/RT skips 60 seconds while playback is ready. When the chrome is hidden, Left/Right also skips 10 seconds. Y or keyboard C opens subtitle-focused options; the gear opens audio and speed. B/Escape closes options or returns to sources. The options panel has a visible Close button and a two-row speed grid. Available tracks/rates depend on the media and decoder. Watch progress is saved locally by title, episode and selected profile. Existing device-wide progress remains available signed out; it is not automatically merged into any profile.

## Audio recovery

Open the gear/options menu and choose an available audio track. The player restores a valid selection if the native media item exposes tracks but none is selected. HTTP(S) streams whose container or labelled codec is unlikely to decode on the native player, such as Matroska or Dolby Digital Plus, open with FFmpeg software audio and stereo downmixing. If a native HTTP(S) source still reports no usable audio, the player retries that software path automatically and restores the saved playback position when possible. **Fix silent audio (compatibility mode)** remains available as a manual retry. Local torrent sessions may already use FFmpeg for supported containers; the retry is not offered for those sessions. If compatibility reopening fails, choose another track or source. This is not a guarantee for every codec or Xbox device.

## Subtitles

Select **CC Subtitles** on the custom playback controls (or press Gamepad Y or keyboard C), then choose a track under **Subtitles**. Embedded tracks use the native media player. External add-on tracks are discovered for the exact movie or episode without delaying playback; choose a track to download it. The external renderer supports plain-text SRT and WebVTT, based on the current media position (including seeking and playback speed). Choose **Off** to disable captions.

The player automatically searches every installed subtitle-capable add-on in parallel and displays results as each responds, identified by provider. You can also choose **Find subtitles with OpenSubtitles** in the subtitle menu to supplement installed providers. This explicit search uses the title or episode ID and does not require installing an add-on. Alternatively, install subtitle add-ons through **Add-ons > Import providers** or sync your Stremio account. Providers may receive the title/episode ID and available video filename, size or hash. External formats other than SRT/WebVTT, compressed subtitle archives, provider-specific authentication and comprehensive Xbox visual coverage are not verified. Physical Xbox playback and live subtitle compatibility were confirmed by the owner.

## Local torrent details

See [embedded torrent storage, profiles and Xbox checks](../local-torrent-server.md). P2P traffic can upload data and expose your IP address to peers. Only use authorised media, allow sufficient storage and choose an appropriate playback mode.
