# Controller navigation

Open Stream uses a shell rail, explicit focus paths and native media controls. Measure layouts in XAML effective pixels instead of assuming a physical 1080p or 4K resolution.

| Control | Behaviour |
| --- | --- |
| D-pad / arrow keys | Move focus between rail and content controls |
| A / select | Activate the focused control |
| B / Escape | Close the current dismissible surface or return through navigation |
| Y | Search from supported shell/main-page contexts; audio/subtitle/speed options in the player |
| Shoulders | Page-specific details navigation where supported |

## Shell and main page

`ShellPage` sends focus from the rail into the content and returns focus to the rail when the content has no leftward candidate. It hides the rail during playback and delegates Back to page-specific handlers before using the frame back stack.

`MainPage` remembers the last focused item when returning from details or playback. The library refresh preserves item containers when the collection is unchanged, supporting controller focus restoration. Provider-management controls use explicit XY-focus relationships.

## Details and player

Details restores the selected stream source after returning from the player, with a fallback to available stream controls.

During startup and rebuffering, the loading surface does not take controller focus. Back remains accessible, native transport controls are hidden, and the controls are restored for an active playable source. Failure retains an accessible Back action.

The optional player settings panel supports a visible Close button and B/Escape. It uses bounded responsive dimensions and a speed grid rather than an overflowing row. When track options rebuild, focus is restored to the corresponding available control where possible.

## Verification

Use a keyboard and a controller. On a real Xbox, verify rail/content transitions, focus visibility, long text, small effective viewport scaling, cancelling buffering, opening/closing options, selecting tracks/speed and returning to the same source. See [Testing](testing.md).
