# Local torrent streaming

Open Stream already supports Stremio-compatible torrent endpoints. Run the companion on a trusted Windows PC with Docker Desktop in Linux container mode. From the repository root:

```powershell
.\Start-TorrentServer.ps1
```

For Xbox, pass the PC's actual private LAN IPv4 address as `-BindAddress` and configure Open Stream's streaming service URL to `http://<PC-IP>:11346/`. Keep the PC running. Allow access only from trusted local devices; do not forward this port to the internet. The server has no app-level authentication. Windows UWP loopback restrictions may require using a separate LAN host instead of localhost.

Use the existing settings connection test (`/settings`) before playback. Direct HTTPS streams remain unchanged. Only stream content you have permission to access. Torrent traffic may include uploads to peers. Stop the companion with Ctrl+C. This is a companion service, not an embedded Xbox torrent engine. The upstream image and playback compatibility must be verified before release.
