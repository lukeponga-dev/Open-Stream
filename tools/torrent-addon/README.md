# Open Stream Downloads

Requires .NET 10 SDK or newer with the ASP.NET Core 10 runtime. Run
`dotnet run` here and open http://127.0.0.1:7485 on this PC.
Copy the private manifest URL into Stremio Desktop's add-on search and install.
Keep the terminal running during transfers and playback. The URL may sync
with your Stremio account. Keep it private.

Paste a trusted BitTorrent v1 magnet in the local page. Refresh for progress.
The entire torrent downloads to ~/Downloads/OpenStream/<infohash>.
Check free space first. There is no quota or automatic deletion. Only one
transfer runs at a time. Stop retains partial data. Submit the same magnet
again to recheck existing pieces. Peers can see your IP and receive pieces
during transfer. Only download and share material you have permission to use.
Never open unexpected executables.

Completed MP4, WebM and MKV files appear under Saved on this PC in Movies.
Refresh Stremio after completion. This service cannot intercept another
add-on's streams or save files on a remote Xbox. No port forwarding needed.

Run `dotnet run -- --self-test` with the service stopped to test using
loopback ports 7485 and 37485 and temporary synthetic data.
