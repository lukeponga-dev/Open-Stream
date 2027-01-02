# Continue Watching

Continue Watching lets you resume movies and individual TV episodes from the Home screen. The row appears when at least one item has eligible unfinished playback and is hidden when the list is empty.

## Using the row

Select a card to resume its saved video. The app opens the title and resolves a playable source. If a source cannot be opened, return to the title to choose another source. Saved progress remains available.

Use the controller's X or Menu button on a focused card to open its actions. On Windows, right-click the card.

| Action | Result |
| --- | --- |
| Resume | Opens the saved movie or episode for playback |
| Start over | Clears the saved resume position for that video and opens it from the beginning |
| Remove from Continue Watching | Removes that video from the active row |
| View details | Opens the title's details and source selection |

Removing a card also suppresses an older imported resume position for the same video on this device. It does not delete the title from the library.

## Tracking and completion

The player samples its position while playing. It records distinct played intervals, so seeking forward and replaying the same interval do not increase the watched total. Pauses and buffering do not earn watch time.

The default policy uses the following values.

| Setting | Default |
| --- | --- |
| Minimum watched time for the row | 30 seconds |
| Periodic save interval | 15 seconds |
| Movie completion | 95% of duration watched |
| Episode completion | 90% of duration watched |

A natural playback-end event also marks the video complete. Completed videos disappear from the row. Progress is saved on pause, seek, navigation away from the player and application suspension as well as periodically. Short sessions can retain a resume position before they qualify for the row.

The defaults are defined by `ContinueWatchingPolicy` in `PlaybackProgressTracker.cs`. They are currently configured in code through `ContinueWatchingPolicy.Current`; the app has no user-facing controls for these values.

## Local storage

The device stores a versioned JSON document in the app's local data folder as `continue_watching.json`. Signed-in profiles use a profile-specific filename prefix. Signed-out history remains separate. Existing local settings history is read as a migration fallback when the JSON file is absent or unreadable.

The store keeps an in-memory snapshot, queues writes in order and replaces the destination file after writing a temporary file. A session sequence prevents older playback sessions from overwriting newer progress. Suspension requests a flush of pending writes.

The app also reads cached Stremio resume positions for the active profile. The latest entry for each video wins when local and cached positions are merged. Local changes and removals are not uploaded as watch-history updates by this feature. Older imported entries lack watched intervals, so new playback establishes the locally tracked intervals.

The local list is bounded to 100 entries per profile and the Home row displays up to 12 eligible videos. Stream URLs are not stored in the local progress snapshot.

## Implementation

| Component | Responsibility |
| --- | --- |
| `PlaybackProgressTracker` | Tracks distinct played intervals and applies completion thresholds |
| `WatchHistoryStore` | Caches and serializes versioned local history, orders writes and rejects stale sessions |
| `WatchHistoryMerge` | Merges local and cached history and filters eligible videos |
| `PrototypeSettings` | Exposes profile-scoped history operations to the app |
| `PlayerPage` | Samples playback and saves progress on player events |
| `MainPage` and `DetailsPage` | Display the row, handle actions and select the saved episode |

## Verification

Run the portable regression harness from the repository root.

```powershell
dotnet run --project tests/ContinueWatching/ContinueWatching.csproj
```

The harness covers seek and pause exclusion, repeated intervals, completion thresholds, independent episode storage, write ordering and stale sessions.

For a Windows or Xbox smoke test, use an authorised movie and series episode.

1. Play for less than 30 seconds and confirm the title does not appear in the row.
2. Play beyond the threshold, return Home and resume from the card.
3. Seek near the end and confirm the seek alone does not mark the video complete.
4. Play through the completion threshold or natural end and confirm the card disappears.
5. Check Start over, removal, details and controller focus.
6. Restart the app and test suspension during playback. Confirm saved positions remain available.
7. Open two episodes of the same series and confirm each retains its own progress.

The portable harness does not validate UWP XAML, native playback or Xbox controller behavior. Verify those on the target devices using the Visual Studio build described in [Building from source](setup-build.md).
