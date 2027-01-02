# Open Stream

Native C# / .NET 10 UWP media client for Windows and Xbox. Follow `docs/wiki/contributing.md` and `docs/wiki/architecture.md`. Do not copy those pages into new docs.

## Build and test

Use Visual Studio MSBuild for the app. Do not treat `dotnet build` as app verification.

```powershell
msbuild "Open Stream\Open Stream.csproj" /restore /p:Configuration=Debug /p:Platform=x64 /p:AppxPackageSigningEnabled=false /p:GenerateAppxPackageOnBuild=false
```

Run the harness that covers the change:

```powershell
dotnet run --project tests/AddonClient/AddonClient.csproj
dotnet run --project tests/AddonSync/AddonSync.csproj
dotnet run --project tests/LibraryState/LibraryState.csproj
dotnet run --project tests/PlayerLoading/PlayerLoading.csproj
dotnet run --project tests/ContinueWatching/ContinueWatching.csproj
dotnet run --project tests/AccountStorage/AccountStorage.csproj
dotnet run --project tests/TorrentBuffer/TorrentBuffer.csproj
dotnet run --project tests/TorrentDecoder/TorrentDecoder.csproj
```

Compile-only success does not prove signing, Native AOT publish, Xbox runtime, or Store readiness. Update wiki verification records only after the checks actually ran.

## Code

- Keep the Kiwi Cloud copyright and `GPL-3.0-only` SPDX header on first-party source files.
- Keep lifecycle, dispatcher, focus, and media events in views. Move presentation state into ViewModels and services incrementally.
- Prefer compiled `x:Bind` for scalar state. Do not bind managed `RelayCommand` directly to native `Button.Command`; use routed Click handlers.
- Marshal media and network callbacks to the UI dispatcher before updating bound state.
- Keep playback engines behind the composition root. Do not share stateful local torrent sessions across player pages.
- Preserve cancellation, profile-scoped state, pending revisions, and provider error isolation. Treat remote data as untrusted.
- Preserve controller navigation, Back, and effective-pixel layout. Show empty or loading notices only when those conditions are true.
- Preserve `Package.appxmanifest` identity, capabilities, and publisher. Do not commit secrets, certificates, personal logs, or unauthorised media.

## Product bounds

Open Stream does not host or supply content. Only use authorised test media. Do not add a client-side cloud API key.
