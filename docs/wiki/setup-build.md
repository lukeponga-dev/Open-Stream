# Setup and build

## Prerequisites

- Windows development machine and Visual Studio with UWP development tools and MSBuild.
- .NET 10 SDK.
- Windows SDK 10.0.26100.0.
- Package restore access and a signing/deployment configuration suitable for your local device.

The project uses `net10.0-windows10.0.26100.0`, UWP, MSIX/AppX tooling and Native AOT configuration. The configured platforms are x86, x64 and ARM64. These are configuration targets, not verified platform support claims.

## Local debugging

1. Open `Open Stream.slnx`.
2. Select **Debug | x64** and restore packages.
3. Build and press F5 to deploy locally. Resolve signing or deployment errors using the appropriate local development certificate rather than changing the Store identity.
4. Check startup, focus navigation and the changed workflow. Rebuild and redeploy after XAML changes.

## Compile-only verification

From the repository root in Visual Studio Developer PowerShell:

```powershell
msbuild "Open Stream\Open Stream.csproj" /restore /p:Configuration=Debug /p:Platform=x64 /p:AppxPackageSigningEnabled=false /p:GenerateAppxPackageOnBuild=false
```

The command checks code and generated XAML without signing or generating an AppX package. Visual Studio MSBuild is required for the full UWP toolchain; do not substitute a generic `dotnet build` for app verification. The standalone test projects use `dotnet run`.

## Assets and clean builds

The runtime Assets directory contains the package tile/target-size families, logo-only native splash variants and shell brand mark. Keep Store artwork in docs/store-art and historical screenshots in docs/screenshots; runtime resources remain in Open Stream/Assets. The package splash is 620x300 at 100 percent and scales to 775x375, 930x450, 1240x600 and 2480x1200. Full-screen promotional artwork is separate from native splash resources.

The asset generator is tools/generate_assets.py (Python with Pillow); changing artwork requires checking each manifest resource and previewing a fresh installation. Regenerated variants may differ slightly from the supplied raster. The bin and obj directories are build outputs; restore/rebuild them after cleaning. Preserve signed release artifacts in AppPackages and source files.

## Packaging and Xbox

- Preserve the package identity in `Package.appxmanifest`; use the assigned publisher information for Store packages.
- Review the package version and signing certificate before producing artifacts. The app-installer output is project-relative (AppPackages); configure the deployed installer URL deliberately before distributing a package.
- For a signed release, use the intended Release/platform configuration and Visual Studio packaging tools. Compile-only success does not validate Native AOT publish, signing, installation, Xbox runtime or certification.
- Install the appropriate candidate on a real Xbox and follow [release verification](testing.md). Before testing streams, configure compatible providers or sign in and sync, then choose a valid playback mode.

See [Troubleshooting](troubleshooting.md) for startup and XAML diagnostic steps.
