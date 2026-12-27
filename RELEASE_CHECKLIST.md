# Open Stream release checklist

Use this checklist for each Store candidate. Tick items only after verifying the exact candidate. Record evidence and any exceptions below. Physical Xbox testing is required for Xbox readiness.

## Candidate record

| Field | Value |
| --- | --- |
| Version and architecture | Pending |
| Commit and package SHA-256 | Pending |
| Xbox model, OS build and test date | Pending |
| Tester and evidence links | Pending |

## Functionality

- [ ] Fresh installation with no existing settings or configured add-ons launches successfully.
- [ ] Controller navigation, visible focus and Back work throughout.
- [ ] Catalogue browsing, search and movie and series details work.
- [ ] Season, episode and stream selection work.
- [ ] Playback starts, stops, seeks and responds to controller controls.
- [ ] Audio and subtitle tracks can be selected and work with an authorised fixture.
- [ ] Unavailable streams and malformed add-on responses produce useful errors.
- [ ] Add-ons can be added and removed, and settings persist after restart.
- [ ] Account sign-in, profile switching and profile-specific state work where supported.

## Stability and performance

- [ ] Repeated navigation and playback do not crash or leave infinite loading screens.
- [ ] Network failures and recovery provide useful feedback.
- [ ] Images load acceptably and memory use remains reasonable during extended use.
- [ ] Suspension and resume work on Xbox.
- [ ] Diagnostics exclude credentials, private URLs and personal viewing history.
- [ ] Run the regression harnesses in [Testing](docs/wiki/testing.md) and record results, including any cleanup failures.

## Store packaging and certification

- [ ] Identity and publisher match the Partner Center product.
- [ ] Release version is incremented and the intended Xbox architecture and device family are supported.
- [ ] Only necessary capabilities are declared.
- [ ] Signed Store package passes package validation and installs on the target device.
- [ ] Privacy and support links are accessible; age rating and declarations match the candidate.

## Third-party content and privacy

- [ ] Bundled media, artwork, logos and dependencies have appropriate rights and licences.
- [ ] Third-party add-ons are identified and the app makes no unsupported affiliation claims.
- [ ] Content access and listing text do not encourage infringement.
- [ ] Privacy policy reflects actual data processing, including playback servers and account sync.
- [ ] Credentials are stored securely and no secrets are embedded unnecessarily.
- [ ] External URLs and add-on responses are validated; HTTPS is used where supported.

## Store listing

- [ ] Title, description, screenshots, icon and Xbox compatibility match the current build.
- [ ] Support and privacy links work.
- [ ] Release notes, pricing and regional availability are reviewed in Partner Center.

## Final Xbox sequence

1. Uninstall the app and install the exact Release candidate on the test Xbox.
2. Launch with no existing settings or add-ons.
3. Configure a known-working authorised add-on.
4. Browse a catalogue and open movie and series details.
5. Select a stream and test playback, audio, subtitles and controller controls.
6. Restart and verify settings and navigation.
7. Record results and submit the exact tested Store package when ready.

## Release decision

Hold release for unresolved crashes, broken controller navigation or supported playback, unresolved content rights, or failed Store package validation. Record remaining issues and the decision here.

| Date | Result or issue | Evidence | Owner |
| --- | --- | --- | --- |
| Pending | Candidate not yet verified | — | — |

See the [Microsoft Store readiness checklist](https://learn.microsoft.com/en-us/windows/apps/publish/store-readiness-checklist) and [Store policies](https://learn.microsoft.com/en-us/windows/apps/publish/store-policies) for submission requirements.
