# Open Stream release readiness — 28 December 2026

**Decision: hold the Store submission.** The managed Windows Release build and local regression harnesses passed. The current working tree has no verified signed Native AOT candidate or physical Xbox test record.

## Evidence

| Check | Result | Evidence and limits |
| --- | --- | --- |
| Managed Windows x64 Release | Passed | Visual Studio 18 MSBuild, .NET SDK 10.0.403, `PublishAot=false`, package generation and signing disabled. Built `Open Stream/bin/x64/Release/net10.0-windows10.0.26100.0/win-x64/Open Stream.dll`. Offline restore used cached packages. |
| Native AOT and Store packaging | Blocked | Offline restore could not find Microsoft.DotNet.ILCompiler and NativeAOT runtime packages. Online restore failed to resolve api.nuget.org. No new signed package was produced. |
| Account storage | Passed | `tests/AccountStorage` covered large values, migration, isolation and sign-out. |
| Add-ons and subtitles | Passed locally | `tests/AddonClient` covered add-on requests, subtitle payloads and profile data. Live subtitle selection on Xbox remains unverified. |
| Add-on sync | Passed | `tests/AddonSync` covered sync and restricted profiles. Live sign-in and switching remain unverified. |
| Library and player UI | Passed locally | `tests/LibraryState` and `tests/PlayerLoading` passed state and UI structure checks. Controller usability remains unverified. |
| Torrent buffering | Passed | `tests/TorrentBuffer` completed local P2P, bounded storage, seeks and cancellation with exit code 0. |
| Windows decoding | Passed | `tests/TorrentDecoder` opened and played the local MP4, then finished with exit code 0. No physical Xbox or live source was tested. |
| Store certification | Unverified | Partner Center status, package identity, WACK results, listing and current submission were not checked in this audit. |

All seven executable harnesses exited successfully on 28 December. The build used a temporary SDK pin to avoid a .NET 11 workload manifest conflict. It was a managed build and does not establish Native AOT compatibility.

## Changes since the previous recorded test results

The [27 December testing record](wiki/testing.md) reported a torrent cleanup exception after the bounded-writer checks. The current TorrentBuffer run completed successfully, including cleanup and cancellation. Windows decoder playback also passed again. Earlier owner-reported Xbox playback and subtitle results do not identify the current package and remain unverified for this working tree.

The current working tree includes changes to navigation, colours, Home and Discover. This audit also reduced sensitive diagnostic output, added the microphone capability used by voice search, and clarified local add-on URL storage in the privacy policy. No commit or Store submission was made.

## Prioritized next steps

1. Restore Native AOT dependencies on a machine with access to the required NuGet feed. Build and sign the intended Xbox package from the final source revision. Record its version, architecture and SHA-256.
2. Install that exact package on a physical Xbox. Verify clean launch, controller focus and B navigation, Home and Discover with and without add-ons, playback, audio and subtitle selection, network recovery, restart and suspend/resume.
3. Verify account login and profile isolation on the target device. Test the default playback server from the Xbox network and confirm the on-device fallback.
4. Run package validation and check identity, capabilities, version, support and privacy URLs, screenshots and age rating in Partner Center. Review content rights, dependency licences and Store distribution obligations.
5. Review the handling of token-bearing add-on URLs. `AccountTextStorage` writes account settings to local files without application-level encryption. Assess secure storage before release and avoid sharing those files.

## References

- [Release checklist](../RELEASE_CHECKLIST.md)
- [Testing record](wiki/testing.md)
- [Package manifest](../Open%20Stream/Package.appxmanifest)
- [Privacy policy](../PRIVACY.md)
- [Microsoft Store readiness checklist](https://learn.microsoft.com/en-us/windows/apps/publish/store-readiness-checklist)
- [Microsoft Store policies](https://learn.microsoft.com/en-us/windows/apps/publish/store-policies)
- [Windows speech recognition requirements](https://learn.microsoft.com/en-us/windows/apps/design/input/speech-recognition)
