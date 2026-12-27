# Open Stream downloads

Run the server on a trusted PC or Pi with Node 24. Run node test.mjs first.
It uses an isolated temporary folder, an ephemeral loopback port and a mock origin.

## Private server

From tools/downloads on Linux, set these in a private shell. Keep the token for pairing.

    umask 077
    export DATA=/mnt/usb/openstream-downloads
    export HOSTS=open-stream-certification.vercel.app
    export TOKEN="$(openssl rand -hex 32)"
    node server.mjs

Verify the USB drive is mounted and writable first. HOSTS is a comma-separated
list of exact trusted HTTPS origin hostnames. Use only hosts you control or trust
to serve authorised files. Redirects, playlists and torrents are unsupported.
Keep the data directory out of the web root. SQLite stores pending source URLs
(including any signed query parameters). Limit access to the service account.
Use a dedicated volume or quota. The limit is 16 GiB per file. Completed files
are retained indefinitely. There is no automatic cleanup.

Bind a private HTTPS reverse proxy on the same machine to 127.0.0.1:7482.
Use a certificate trusted by the console. Keep access logs off for secret URLs.
Do not forward the port publicly. No proxy or service is installed by this project.

## Open Stream

Use a Debug build for local testing. In Downloads, enter the HTTPS origin
without a path and the TOKEN value, then Connect. Pick a direct source on a
details page. Confirm the title and host on the Downloads page. This sends
the original URL to the paired server. The queue is shared across all profiles
using that server. Use a separate server for each trust group.

Choose a row to pause, resume, cancel or play. Resume starts over unless
the origin has a strong ETag and supports range requests. Playback tickets
expire after six hours. Restart playback for a new ticket.

Release checks the active Store add-on offer token OpenStreamPremium.
Confirm that exact product ID in Partner Center before shipping.
This is an app-side check. The server independently trusts anyone with TOKEN.

## Optional private Stremio catalogue

Before starting the server, set PUBLIC_URL to the reachable HTTPS origin
without a trailing slash and CATALOG_KEY to another independent random hex
secret (openssl rand -hex 32). Install the following URL in Stremio,
substituting the real values.

    https://your-private-host/CATALOG_KEY/manifest.json

Anyone with the catalogue URL can watch completed videos. Stremio may sync
the URL to your account. Never put TOKEN in the manifest URL. The catalogue
lists saved videos individually under Movies, including individual episodes.
Queue controls are available inside Open Stream.
