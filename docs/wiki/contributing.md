# Contributing

These guidelines describe the current engineering conventions; they are not a separate contribution or licensing agreement. Grok Build loads the shorter project rules in [`AGENTS.md`](../../AGENTS.md).

## Code and UI

- Keep native lifecycle, dispatcher, focus and media events in views and platform adapters. Extract observable presentation state and business logic into ViewModels or services incrementally.
- Prefer compiled scalar XAML bindings and preserve the managed command boundary described in [Architecture](architecture.md).
- Keep playback engines coordinated through the composition root; do not share stateful local torrent sessions across player pages.
- Preserve cancellation, account-scoped state, pending revisions and provider error isolation. Treat remote data as untrusted input.
- Preserve controller navigation and effective-pixel layout. Keep loading states truthful and only show empty notices when their condition is true.
- Add concise comments for non-obvious lifecycle, interop, cancellation and persistence decisions. Avoid comments that merely restate the code.

## Verify changes

1. Run the relevant regression projects and Windows x64 compile-only build.
2. Test the changed UI under the debugger, including keyboard/controller focus and back navigation.
3. For provider/account/playback changes, use authorised test fixtures and inspect diagnostics.
4. Verify hardware, signing and release packaging separately before claiming compatibility or readiness.
5. Update the appropriate wiki page and root README when setup, architecture or user-visible behaviour changes; update the verification record only when the checks were actually run.

See [Testing and release verification](testing.md).

## Licensing and scope

Open Stream project code is licensed under [GNU GPL version 3](../../LICENSE.txt) (`GPL-3.0-only`). Preserve the Kiwi Cloud copyright and GPL-3.0-only SPDX headers in first-party source files, which point to the full [copyright and warranty notice](../../NOTICE.md). Identify modifications and review applicable source-distribution obligations before releasing binaries. Third-party components retain their own license terms. Do not add account secrets, certificates, personal diagnostic logs or unauthorised media to the repository.
