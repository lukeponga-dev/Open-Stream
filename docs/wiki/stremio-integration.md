# Stremio integration

Open Stream is an independent Stremio-compatible client. It does not require a separate Open Stream account.

## Authentication and synchronisation

1. Open **Profile** and sign in with existing Stremio credentials. The registration action opens the official sign-up page.
2. **Continue with Facebook** initiates the external Stremio sign-in flow. Complete it in the browser and return to the app; do not enter a Facebook password into Open Stream.
3. The app attempts to restore the saved session at startup. Account-session secrets are stored through Windows Credential Locker.
4. Choose **Sync account** to synchronise account collections. The add-ons page also exposes a sync action.

To use another profile, open **Profile → Switch Stremio profile**, select an available profile, enter its PIN if required, then choose **Switch and sync**. Open Stream authenticates the selected profile via Stremio; a failed PIN leaves the existing profile active. Add-ons, library and local Continue Watching are isolated by profile ID. Profiles that cannot manage add-ons use download-only add-on sync. Active and main-account credentials are stored in Windows Credential Locker where available; PINs are not saved. Sign-in, profile switching and account sync also import the selected profile's Stremio resume positions. Open Stream merges these with local progress by playback recency and keeps completion markers locally. Playback progress is not uploaded to Stremio yet; pre-existing device-wide history remains available signed out.

## Provider resources

`StremioAddonClient` retrieves manifests and requests catalogue, metadata and stream resources. Configured URLs can contain path prefixes and query parameters: the client replaces only the manifest path, retains query parameters, and escapes identifiers. The manifest is checked for resource support before making calls.

Successful responses are cached and shared across pages: manifests for 10 minutes, catalogues for 5 minutes, metadata for 20 minutes, and streams and subtitles for 2 minutes. The cache keeps at most 80 resource entries. An explicit Home refresh clears the catalogue, metadata and stream cache.

For metadata, the built-in Cinemeta provider is tried first. If metadata is missing, or a series lacks episode metadata, configured metadata and stream providers are queried concurrently. A complete matching response is preferred in configured provider order; a partial response can be retained when completeness is unavailable. Pending removed providers are excluded. An individual provider failure does not imply that every provider failed; caller cancellation is propagated.

The details view selects the appropriate movie or episode identifier, streams results progressively where available, deduplicates candidates and filters unsupported sources. Movie details start that stream request while metadata is still loading. Before cards are shown, `DetailsPage` reads the configured playback server's `stats.json` through `StremioStreamingServiceClient.GetCacheAsync`. `StreamingServerCache` marks a torrent only when the server's downloaded byte count covers every file in that torrent. A selected file inside an incomplete season pack stays unmarked. If the stats check fails, discovery continues without those server marks.

## Resilient collection sync

- Pending provider removals take precedence over downloaded account add-ons.
- Existing local sources are retained when their manifest is temporarily unreachable. Providers are classified independently.
- Cancellation is checked before persisting collections; pending removals are cleared only after the required remote update succeeds.
- Library sync is serialised, deduplicates remote records by ID and retains local additions/removals as pending revisions until acknowledged.
- When an upload completes, only revisions included in that sync are acknowledged, so edits made while the network request was in flight are retained.
- The cached library refreshes when opened, when account collections refresh and when returning from details. Its empty-state notice reflects the populated collection.

These operations depend on the user account, providers and network. They do not guarantee complete metadata, availability, sign-in success or playback compatibility. See [Troubleshooting](troubleshooting.md) and [Testing](testing.md).
