# Add-ons and accounts

Add-ons provide catalogue, metadata, stream or subtitle information. Open Stream is a client and does not host content. The resources available depend on the providers you configure.

## Sync from Stremio

1. Open **Profile**.
2. Select **Sign in and sync** using your existing Stremio credentials, or follow **Continue with Facebook** in the browser.
3. Return to Open Stream after sign-in. Use **Sync account** or the sync action in **Add-ons** if your collection does not appear.
4. Browse a title and look for available streams.

The app attempts to restore your saved session. Your library and providers are associated with the account, while local viewing progress is separate. The sync process retains pending local edits until acknowledged.

Stream cards show **RD+** when the stream name, title, description or filename contains `RD+`, or when the playback server reports that the whole torrent is downloaded. A bare `RD` label and a partial server download stay unmarked.

## Configure a provider manually

Open **Add-ons**, choose the import/provider configuration action, and enter a trusted compatible HTTPS manifest address. Select **Import providers** to save it. Use the provider's documented manifest address, including any required path or configuration parameters.

Do not enter passwords into untrusted providers, share private configured URLs, or use providers that distribute media without authorisation.

## Subtitle add-ons

Import a trusted compatible manifest advertising the Stremio `subtitles` resource, or sync subtitle add-ons from your account. Start a video and press Gamepad Y to select a subtitle. External plain-text SRT and WebVTT files are supported; the selected file is downloaded separately from the video. See [Playback](playback.md).

## When an add-on is not working

- Check connectivity and the provider's manifest availability.
- Ensure the provider supports the title, episode and resource you requested.
- Retry sync after a temporary outage.
- Review the in-app diagnostics and report failures without exposing session credentials or private URLs.

More technical background is available in [Stremio integration](stremio-integration.md).
