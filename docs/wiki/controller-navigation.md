# Controller navigation

Open Stream uses a shell rail, explicit focus paths and custom playback controls over the native media pipeline. Measure layouts in XAML effective pixels instead of assuming a physical 1080p or 4K resolution.

| Control | Behaviour |
| --- | --- |
| D-pad / arrow keys | Move focus between rail and content controls |
| A / select | Activate the focused control |
| B / Escape | Close the current dismissible surface or return through navigation |
| Y | Search on the main page; jump to the stream shelf on details; subtitle options in the player |
| LB/RB | Seek backward/forward 10 seconds during playback; page-specific navigation elsewhere |
| LT/RT | Seek backward/forward 60 seconds during playback |

## Shell and main page

`ShellPage` sends focus from the rail into the content and returns focus to the rail when the content has no leftward candidate. It hides the rail during playback and delegates Back to page-specific handlers before using the frame back stack. Expanding the rail reserves that width so titles and actions reflow beside it. On short windows the rail shrinks its targets, then scrolls if every destination still cannot fit.

`MainPage` remembers the last focused item when returning from details or playback. The library refresh preserves item containers when the collection is unchanged, supporting controller focus restoration. Provider-management controls use explicit XY-focus relationships.

## Details and player

Details opens on a full-bleed title backdrop with Play focused first. The title stays on the first screen. Down moves through seasons, episodes and the stream shelf; Left/Right browse sources; Y jumps to streams; LB/RB change season. Stream cards show RD+ when the add-on name, title, description or filename contains RD+, or when the playback server reports that the whole torrent is downloaded. A bare RD mark and a partial server download stay unmarked. Wide layouts also show the poster beside the title. Series use a shorter hero so seasons and episodes remain visible. Details restores the selected stream source after returning from the player, with a fallback to available stream controls.

During startup and rebuffering, the loading surface does not take controller focus. Back remains accessible, custom transport chrome is hidden during initial preparation, and controls are available for an active playable source. Rebuffering displays a non-interactive spinner without resetting focus or the existing chrome. Failure retains an accessible Back action.

When the chrome is hidden, A/Enter, Menu/View or Up/Down reveals it without triggering a command; Left/Right skips 10 seconds. With the chrome visible, directional input moves focus and A selects. Shoulders and triggers work regardless of chrome visibility when playback is ready; mouse movement also reveals it. The overlay normally auto-hides after five seconds when appropriate. The optional player settings panel supports a visible Close button and B/Escape. It uses bounded responsive dimensions and a speed grid rather than an overflowing row. When track options rebuild, focus is restored to the corresponding available control where possible.

## Verification

Use a keyboard and a controller. On a real Xbox, verify rail/content transitions, focus visibility, long text, small effective viewport scaling, cancelling buffering, opening/closing options, selecting tracks/speed and returning to the same source. See [Testing](testing.md).
