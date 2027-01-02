# Installation

## Windows

1. [Check Open Stream in the Microsoft Store](https://apps.microsoft.com/detail/9MTFZRW9BB6L). Confirm the publisher is Kiwi Cloud and that the listing offers installation for your device.
2. If available, select **Get** or **Install**, then launch Open Stream from the Start menu.
3. If the Store listing is unavailable, check [GitHub Releases](https://github.com/lukeponga-dev/Open-Stream/releases) for an explicitly supported, signed installer. Do not treat a source-code ZIP as an installer.
4. If no suitable package is available, developers can follow [Building from source](setup-build.md) to deploy a Debug build.

## Xbox

1. Open the Microsoft Store on your console and search for **Open Stream** by **Kiwi Cloud**.
2. Install only if the Store lists the app as compatible with your console.
3. Developers testing on their own Xbox in Developer Mode should follow [Building from source](setup-build.md). Development deployment is not a retail Store installation.

**Availability and validation (27 December 2026):** The Store and GitHub installer availability could not be independently confirmed for this documentation update. The Windows x64 Debug project built successfully, and physical Xbox playback plus signed Release Native AOT package testing were confirmed by the owner. The latest TorrentBuffer rerun found an open cleanup exception. Current Microsoft Store certification remains pending. Later application changes are outside that 27 December record. See [Testing](testing.md).

## After installation

Open [Getting started](getting-started.md) to configure providers, optionally sign in, and select a playback mode. If installation or launch fails, see [Troubleshooting](troubleshooting.md).
