# Playback guide

## Choose a playback mode

Open **Settings > Playback server**.

| Mode | Selection | What happens |
| --- | --- | --- |
| Direct HTTP(S) | Select a supported direct source | Native player opens the direct media URI independently of torrent settings |
| Remote torrent | **Use remote server** | Resolve via the configured compatible service, then probe and open its media URL |
| Embedded torrent | **Play on this device** | Retrieve authorised media directly using the session-scoped MonoTorrent engine |

Fresh settings use the deployment-specific HTTPS endpoint in `PrototypeSettings.DefaultStreamingServiceUrl`. The current default is a Tailnet hostname; the developer's network configuration determines access. Do not assume a public server or availability for certification. On Xbox the saved remote address is not automatically tested at startup; use the connection action. Windows attempts the saved server check without blocking browsing. **Forget server** clears the saved address; selecting local playback preserves the address for later use. Use a trusted service.

## Loading and buffering

The player displays the current title, preparation stage, elapsed time, progress and supporting details. Typical stages include connecting to the source, preparing a remote stream or local torrent, checking the video source, opening native media and buffering video.

- A genuine measured initial buffer or native buffer fraction is shown as a percentage. When progress cannot be measured, the indicator is indeterminate rather than a fabricated estimate.
- During local preparation, available diagnostics can include connected peers/seeders, download rate and buffered data.
- The native transport controls are hidden while the loading surface is active; **Back to sources** or Gamepad B cancels or leaves the current navigation.
- Rebuffering after media has opened is distinct from startup. The image backdrop is hidden in that state and the native player resumes when data is available.
- If preparation or decoding fails, the card reports the reason and offers the existing back action. Diagnostics retain technical context.

Current timing limits include a 60-second preparation deadline for remote/direct requests, up to five minutes for local preparation, a separate native-open timeout (30 seconds for remote/direct, two minutes for local), and a 15-second server media-probe timeout. These are implementation limits, not a promise that a source will open.

## Playback controls

During normal playback, use the native transport controls. Gamepad Y opens audio, subtitle and speed options; B/Escape closes options or returns to sources. The options panel has a visible Close button and a two-row speed grid; controller focus is restored where possible after changing options. Available tracks and supported rates depend on the media and decoder. Watch progress is saved against media/episode identity when applicable.

## Local torrent details

See [embedded torrent storage, profiles and Xbox checks](../local-torrent-server.md). P2P traffic can upload data and expose your IP address to peers. Only use authorised media, allow sufficient storage and choose an appropriate playback mode.
