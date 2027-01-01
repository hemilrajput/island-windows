# Settings contract and recovery

Persist preferences at `%LOCALAPPDATA%\Island\settings.json`. Keep the last validated backup at `settings.previous.json` in the same folder. Never save window handles, live task contents, process arguments, agent prompts or credentials in preferences.

## Example configuration

This example represents two displays after the laptop has been confirmed by the user. Fingerprints are synthetic. A fresh install has an empty `profiles` array and all integrations off.

```json
{
  "schemaVersion": 1,
  "displayMode": "all",
  "routing": "sourceFirst",
  "soundEnabled": false,
  "launchAtSignIn": false,
  "presentationHidden": false,
  "motion": "system",
  "theme": "system",
  "hoverOpenMs": 220,
  "hoverCloseMs": 350,
  "shortcuts": {
    "tasks": "Ctrl+Alt+I",
    "presentation": "Ctrl+Alt+Shift+I"
  },
  "defaults": {
    "anchor": "center",
    "topGapDip": 8,
    "offsetXDip": 0,
    "compactWidthDip": 168,
    "compactHeightDip": 36,
    "privacy": "generic",
    "fullscreen": "hide"
  },
  "integrations": {
    "buildCli": false,
    "codex": false,
    "claudeCode": false
  },
  "profiles": [
    {
      "id": "9d8b5747-146e-4a05-badb-806a080711e2",
      "label": "Laptop",
      "fingerprint": "example-internal-01",
      "enabled": true,
      "overrides": {
        "privacy": "details"
      }
    },
    {
      "id": "3f4b08bf-80e8-4f2f-ad2b-2ea0b7714624",
      "label": "Desk monitor",
      "fingerprint": "example-desk-02",
      "enabled": true,
      "overrides": {
        "anchor": "right",
        "topGapDip": 12,
        "offsetXDip": -24,
        "compactWidthDip": 192,
        "privacy": "generic"
      }
    }
  ]
}
```

## Validation rules

| Key | Contract |
|---|---|
| `schemaVersion` | Positive integer. The current reader writes version 1. |
| `displayMode` | `all`, `primary` or `selected`. Unknown values fail validation. |
| `routing` | `sourceFirst`, `foregroundFirst` or `primaryOnly`. This changes banner placement, not which screens show islands. |
| `soundEnabled`, `launchAtSignIn`, `presentationHidden` | Booleans. Default false. Restore an explicit presentation hide across restarts. `launchAtSignIn` adds or removes one value named `Island` under the current user's `Run` key. Island never changes the separate on/off switch in Windows' Startup apps, and leaves an entry that points to another copy of Island. |
| `nowPlaying` | Boolean. Default false. Reads the current media session from Windows while on. Written only when true, because versions before it reject unknown keys: turn it off before going back to one. |
| `songsEverywhere` | Boolean. Default false. Shows song titles, artwork and lyrics also on displays that hide project names. Mirrored and unverified displays stay generic. Written only when true, like `nowPlaying`. |
| `lyrics` | Boolean. Default false. Shows synced lyrics on the card, wherever song titles may be shown. Needs `nowPlaying`. Sends the title, artist and length of the song to lrclib.net while the card is open. Written only when true. |
| `musicPlayer` | Boolean. Default false. Offers YouTube Music and Spotify on the card, in a window of Island's own. Turning it off stops the player and keeps its sign-in. **Clear now** in Settings deletes that. Written only when true, like `nowPlaying`. |
| `blockAds` | Boolean. Default false. Keeps ads out of YouTube Music and the user's websites with uBlock Origin Lite, which Island downloads from its project on GitHub into its own folder. It rests while Spotify is open. Turning it off deletes the copy. Written only when true. |
| `takeTurns` | Boolean. Default true. The small island goes through running tasks, the timer, the song and the time. When false it shows only the most important. Written only when false. |
| `microphone` | Boolean. Default false. Shows the mute button and turns on the `shortcuts.microphone` binding. Written only when true, like `nowPlaying`. |
| `sensorUse` | Boolean. Default false. Shows when an app uses the microphone or camera. Written only when true, like `nowPlaying`. |
| `quickControls` | Boolean. Default false. Adds the Controls page to the card. Written only when true, like `nowPlaying`. |
| `home` | Boolean. Default true. Adds the clock, battery, PC load and tiles to the card, and the time, battery and network to the small island while nothing else needs it. The task strip never shows them. Written only when false, because versions before it reject unknown keys. |
| `desktopWidget` | `none`, `topLeft`, `topRight`, `bottomLeft` or `bottomRight`. Default none. Puts that overview on the desktop of every display with an island. Nothing is shown while `home` is false. Written only when not the default. |
| `ownTaskbar` | Boolean. Default false. Lays Island's own taskbar over the one of Windows on every display that has one along the bottom. The one of Windows is see-through meanwhile and comes back when Island ends. Written only when on, because older builds reject it. |
| `gameStrip` | Same values as `desktopWidget`. Default none. Shows how busy the PC is over full-screen apps, and turns on the `shortcuts.gameStrip` binding. Does not need `home`. Written only when not the default. |
| `shelf`, `clipboardHistory`, `reminders`, `calendar`, `notes` | Booleans. Default false. Each turns on one feature. Written only when true, like `nowPlaying`. Their content is never in this file. The rules are in [SECURITY.md](SECURITY.md). |
| `notifications` | Boolean. Default false. Shows new notifications of other apps on the island. Written only when true, like `nowPlaying`. |
| `notificationsWithoutText` | Up to 20 app names of 60 characters. Default `["Slack"]`. The island says only that these apps have a new message. Upper and lower case are the same, and a name also covers its website in a browser that names it. Written only when changed. |
| `capture` | Boolean. Default false. Turns on screenshots, recordings and the colour picker, with their tiles and the `shortcuts.screenshot`, `shortcuts.colorPicker` and `shortcuts.record` bindings. Written only when true, like `nowPlaying`. |
| `motion` | `system` or `off`. System follows Windows reduced-motion settings. |
| `theme` | `system`, `dark` or `light`. High contrast overrides the chosen palette. |
| `shape` | `floating` (default), `attached`, `taskStrip` or `taskbar`. Attached touches the work area edge and ignores `topGapDip`. The fixed task strip uses 6 DIP corners and starts at top right with offset −160 when position and offset are inherited from the standard centred defaults. No profile is rewritten on style change. The default omits this key. `taskbar` puts the island on the Windows taskbar and ignores `anchor` and `topGapDip`. `offsetXDip` still moves it, within the free part. Older builds reject `taskStrip` and `taskbar`, so switch back to floating before a downgrade. |
| `surface` | `solid`, `frosted` or `black`. Default solid. Frosted draws soft colours from the wallpaper behind the island. Black is pure black in either theme. High contrast always uses solid. Older builds reject `black`, so choose another one before going back. Written only when not the default, like `nowPlaying`. |
| `cornerRadiusDip` | Integer 0-18. Default 18, which makes the small island a pill. Written only when not the default, like `nowPlaying`. |
| `weather` | Object with `name` (1 to 80 printable characters), `latitude` and `longitude`. Absent by default, which means off. Settings writes it when the user picks a city, rounded to two decimals, and removes it again. Needs `home`. |
| `sites` | Array of at most 6 distinct `https` addresses, in the order they are shown on the card. Absent when empty. The file is not encrypted, so an address that contains a key or password does not belong here. |
| `worldClocks` | No longer used. Accepted from versions up to 0.2.0 and dropped with the next change. |
| `hoverOpenMs` / `hoverCloseMs` | Integer milliseconds in 100-1500 / 100-2000. |
| `shortcuts` | Distinct, validated chords. Written as `Ctrl+Alt+I`: two or more of Ctrl, Alt, Shift and Win, then A-Z, 0-9 or F1-F24. Allow disabling a binding with null. `microphone` defaults to `Ctrl+Alt+M`, `screenshot` to `Ctrl+Alt+Shift+S`, `colorPicker` to `Ctrl+Alt+Shift+C`, `record` to `Ctrl+Alt+Shift+R` and `gameStrip` to `Ctrl+Alt+Shift+G`, or to off when an older file already uses that for something else. A registration conflict disables that binding in this session and offers a tray alternative. |
| `anchor` | `left`, `center` or `right` on the top edge of the work area, or `leftSide` or `rightSide` halfway down a side. Builds from before the side positions reject a file that uses them. |
| `topGapDip` / `offsetXDip` | Integers 8-240 / -4096 to 4096. On a side, the gap is from that side and a positive offset moves down. Clamp the final rectangle after applying scale. |
| `compactWidthDip` / `compactHeightDip` | Integers 120-400 / 32-64. Default 168 × 36 DIPs. |
| `privacy` | `generic` or `details`. Global default must remain generic. Details require explicit opt-in on a confirmed individual profile, in Settings or with the lock on the card. `generic` is **Hide project names** in Settings: the card and notices say what happens and in which tool, and never the project. A mirrored or unconfirmed display only counts, whatever this says. |
| `fullscreen` | `hide` or `show`. The override never takes precedence over lock or presentation mode. |
| `integrations` | Exact boolean flags. Missing flags are false. No producer is registered by detecting an installed tool alone. `codex` is stored but has no effect until that adapter is verified. |
| `profiles` | At most 64 saved profiles, each with a unique UUID, enabled flag, display label of 1-40 printable characters, a local fingerprint and partial overrides from the defaults object. |

Treat settings as input. Cap file size at 256 KiB and JSON nesting at eight levels. Reject unknown keys and duplicate property names. A missing key takes its safe default, except `schemaVersion`, which is required. Reject unsupported enum values, invalid types and ambiguous overrides. Reject conflicting identifiers. Where a previously valid hardware fingerprint becomes ambiguous at runtime, withhold details and request reassignment.

## Resolve a display

1. Start from built-in safe defaults. Merge validated user defaults.
2. Match the current surface according to [MULTI_MONITOR.md](MULTI_MONITOR.md). Apply overrides only from a unique, confirmed profile.
3. New, remote, cloned or ambiguous surfaces cannot display details. The one exception is `songsEverywhere`, for songs on new displays only. Do not inherit `details` from the primary screen. Apply effective display mode and `enabled`.
4. Apply global hide, lock, fullscreen and geometry restrictions before rendering any text. Runtime restrictions never overwrite persisted preferences.
5. Recalculate geometry from current DPI and work area. Discard historic pixel coordinates.

**Example.** A right-anchored 192 DIP island on a 100% monitor with work area `[-2560,0,0,1400)` and offset `-24` starts at `x=-224` and `y=12`. The 8 px right margin, 192 px width and 24 px inward adjustment all count. Disconnecting the display does not erase its profile.

## Persistence

- One writer serialises a complete immutable configuration. Debounce normal edits by 300 ms. Apply privacy restrictions immediately in memory. Flush privacy changes promptly.
- Serialize to a fresh temporary file in the same directory. Flush, read back and validate. Replace the previous file atomically with a backup when supported. Use a same-directory move for the first write. Only one writer may commit at a time.
- On an invalid file, keep a recoverable copy. The next successful save moves it to `settings.invalid.json`, leaving the good backup in place. Read a validated backup if available, force generic privacy and disable integrations until reviewed. If recovery fails, use safe defaults. Never enable more access because parsing failed.
- If a future schema version is opened by an older build, preserve the original untouched. Use read-only safe defaults, explain the incompatibility and offer manual export. Do not overwrite the newer file on shutdown.
- Implement sequential migrations as pure functions. Keep one fixture for each previous schema and confirm migration is repeatable.
- If persistence fails, keep the safer settings in memory, show a persistent save error and offer retry. Avoid claiming a preference will survive restart.
- **Reset layout** clears geometry overrides only. **Forget display** deletes one matching profile after confirmation. **Reset application** is a separate explicit action with a list of affected files.

## What remains ephemeral

Task history, source HWND associations, latest foreground monitor, snoozed banners, current hover state, routing reservations and event IDs live in memory. If a process restarts, the UI begins with an empty list until new events arrive. The tray must still allow recovery when every enabled monitor disappears.
