# Security and privacy baseline

**Report a security problem** privately with [Report a vulnerability](https://github.com/hemilrajput/island-windows/security/advisories/new), not in a public issue.

## Trust boundaries

The user’s Windows account, the desktop application, each local sender, the external displays and optional coding tools are separate trust decisions. A user who can see one monitor might be a client or an audience. Even a process owned by the same user can report false status. Treat incoming reports as informational.

Island V1 needs no administrator rights, cloud account, database credentials, SSH keys or publicly listening service. Do not collect clipboard history or notification contents without the user's choice, and never microphone audio or global keystrokes. Read the screen only when the user presses the screenshot or colour shortcut.

## Failure cases to design for

| Risk | Prevention | Verification |
|---|---|---|
| A projector receives project names | Force generic content on unrecognised or cloned displays. Global presentation hide closes task details and mutes sounds. | Connect a projector with fake tasks running. Use presentation hide before mirroring. |
| A local app sends a fake success | No command authority. Mark reports as local status. Require the original terminal for verification. | Submit a synthetic success from a test sender. Check it cannot trigger deployment or open a URL. |
| Remote or other-session access | Reject remote pipe clients. Apply a restrictive user/logon ACL and verify the actual peer session. | A second Windows test account and remote test client cannot connect. |
| An event carries a script or private path | Strict schema, finite states, alias allowlist and internally generated labels. | Unknown fields, paths, line breaks, control codes and markup fail validation. |
| An AI hook receives private data | Select minimal fields in memory, send no raw requests, silence logs and avoid model calls. | Use a distinct fake secret and search all logs, preferences, diagnostic exports and visible labels for it. |
| Renderer or sender freezes | Short deadlines, bounded queues, cancellable work and independent shutdown. | Simulate a stalled sender and disconnect a monitor concurrently. |
| A stale display ID or HWND is reused | Validate the topology generation, owner and process lifetime. | Destroy a test source, create another window and confirm the original action becomes unavailable. |
| Another app claims a shortcut | Register the exact shortcut once. Explain any failure and retain a tray route. | Reserve a binding in a test utility then start Island. |

## Local communication rules

1. The receiver accepts only bounded, versioned messages from the current local interactive logon. Restrict pipe access to the intended logon security identifier. Use the minimum rights needed for the client to read and write data. Prevent clients creating additional server instances.
2. On Windows, a native `CreateNamedPipeW` server can specify `PIPE_REJECT_REMOTE_CLIENTS` and an explicit security descriptor. Reserve the first instance exclusively where appropriate. If binding or ACL creation fails, leave integrations disabled. The desktop UI must still work.
3. On the .NET side, `PipeOptions.CurrentUserOnly` helps verify the account and elevation level. It is insufficient by itself to enforce local-only or single-session access. Choose an implementation that also enforces the preceding native requirements. Verify server identity before forwarding even a redacted event.
4. Validate peer identity and session from the operating system. Never rely on claimed JSON user IDs, process IDs, a pipe name or a sender-supplied monitor. Keep all reporters non-elevated. Avoid broad network and administrator exceptions.
5. Apply frame-size, concurrency and timeout bounds from [INTEGRATIONS.md](INTEGRATIONS.md). Reject unknown fields. Prevent control actions from being smuggled through a status event. No shell execution, URL dispatch, arbitrary file reads or automatic permission approvals.
6. If tooling uses an additional adapter endpoint, give it the same restrictions. Keep the optional “show settings” signal separate. Do not offer a remote HTTP fallback.

## Screen privacy

- New surfaces hide project names. They show which tool works, waits or is done, because Island never learns what a coding session is about, and a build or test without its project says only that. Ambiguous and mirrored surfaces display counts only. A per-screen switch to details requires positive user action: Settings, or one click on the lock of that display, which also saves it. Clone groups stay generic. Presentation mode hides every overlay.
- Apply privacy before constructing view text. Remove sensitive strings from automation names, tooltips, cached visual snapshots, animation buffers and tray previews. Rebuild a redacted presentation when privacy tightens.
- Normal task and settings windows need their own protection. Collapse or redact the task window if it moves to a generic screen or spans any protected region. Avoid showing project aliases on the settings page.
- Windows capture-exclusion APIs can be evaluated as defence in depth. They depend on the capture path. They cannot prevent someone from photographing a screen or guarantee every conferencing client behaves identically.
- Warn the user to enable presentation mode **before** mirroring or sharing. A Windows display notification can arrive after the audience has seen the first frame. Test with harmless material.

## Local data and diagnostics

| Data | Retention |
|---|---|
| Preferences | Local app folder until reset. Versioned backup with identical permissions. |
| Song titles and artwork | Memory only. Shown on displays set to show details. The user can also allow them on displays that hide names (`songsEverywhere`). A display connected later is then included, a mirrored or unverified one never. Lock and Hide all apply. |
| Tasks, their timelines, sender associations and dedupe records | Memory only, with the caps in [INTEGRATIONS.md](INTEGRATIONS.md). Clear on exit. |
| Song title, artist and artwork | Memory only, while now playing is on. Never logged or sent anywhere. Treated as untrusted text, and artwork over 8 MiB is ignored. |
| Microphone and camera use | Memory only, while the sign is on. Island reads Windows' own usage records and the mute state. It never opens either device, records, or reads device names. App names are details. |
| Quick controls | Read while the Controls page is open or the volume is on the card, and changed only by a click or drag there. Island never reads network names, Bluetooth device names or sound device names. |
| Battery, network and PC load | Memory only, while Home or the game strip is on. Battery level, the kind of network, how busy the PC is and how many bytes its network adapters moved. Network, program and device names, addresses and destinations are never kept. |
| Apps, window titles and previews on Island's own taskbar | Only while it is on. Memory only, never logged or sent. Titles are read when a preview opens, and Windows draws the pictures, so Island never holds them. Displays that hide names show neither. |
| Lyrics | Off unless the user turns them on. The title, artist and rounded length of a song go to lrclib.net over https, and only while the card is open on a display that may name the song. No account, cookies, app name or redirects. As with any website, it sees the address of the PC and can link the songs to it. At most 30 answers stay in memory until Island exits. |
| Music players | Off unless the user turns them on. Cookies and other data of the two websites, in Island's `player` folder until the user clears it. See below. |
| Sound level | While a song plays and its wave can be seen, Windows' own loudness value for the output is read. No sound is recorded or kept. |
| File shelf | Paths only, in memory, cleared on exit. Island never opens, copies, moves or deletes the files. Paths and names are details. |
| Timer and reminders | Reminder text and times in one file, encrypted for this Windows account. The timer is memory only. Reminder text is a detail. |
| Screenshots | Off unless the user turns them on. The still pictures of the displays are in memory only until an area or colour is chosen. The chosen area is saved to the Island folder in Pictures and copied to the clipboard. Backup software may upload that folder. Islands are left out of the picture. The Tasks window is not. |
| Recordings | Off with the same switch. One display as a video without sound, saved to the Island folder in Videos, where backup software may upload it. Everything on that display is in it, except the islands. It never starts by itself, and every island shows it with a way to stop it. |
| Wallpaper | Only with the frosted surface: a 640 pixel wide copy in memory. The path is used to open the file and is never saved, shown or logged. |
| Weather | Off until the user picks a city. Island never asks Windows where the PC is. The typed city goes to open-meteo.com once, then its position to about a kilometre at most every half hour, and only while a Home page is open. No account, cookies, app name or redirects. As with any website, it sees the address of the PC. The city is in the settings file, readable like the rest of it. |
| Notes | The list and the note in one file, encrypted for this Windows account and saved after each change. Never in the log or the settings file. A line that was typed but not added stays in memory only, and leaves the window with the page. Turning the feature off keeps the file. |
| Calendar | The .ics link in one file, encrypted for this Windows account. Events stay in memory. See below. |
| Notifications | Off unless the user turns them on. The app's name, picture and text of a new notification, read through Windows' own interface and in memory only while it waits or shows. Older ones are not read, only counted past. Never logged, saved or sent, and never dismissed. The text is a detail, and for apps on a list, Slack by default, it is never shown. |
| Clipboard history | Off unless the user turns it on. See below. |
| Diagnostic logs | Rotate at 1 MiB. Keep at most three files and remove records older than seven days. Include counters, error categories and timings only. |
| Diagnostic export | User-initiated, local, previewable. Exclude task text, file paths, account details, raw EDIDs and sender payloads. |
| Hook configuration | Only explicitly requested changes. Track precisely which entries the app owns so they can be removed safely. |

Do not send usage data or crash dumps automatically. Keep optional debug logging redacted as well. A future user-approved secrets feature needs its own storage design. No plaintext tokens in configuration.

## Clipboard history decision

Copied text can hold passwords, customer data and keys, so this feature has stricter rules than the others.

- Off by default, with its own switch and explanation. Turning it off forgets everything that is not pinned.
- Content is skipped when the app that copied it marks it as excluded: `ExcludeClipboardContentFromMonitorProcessing` or `Clipboard Viewer Ignore` is present, or `CanIncludeInClipboardHistory` is zero. Blocks that contain a private key are skipped too. A password copied from an app that sets no mark is kept like any other text, and Settings says so.
- Unpinned items live in memory only, for at most ten hours, and are gone when Island exits. Pinned items and snippets are saved in one file, encrypted for this Windows account.
- One button clears the history. Content appears only on displays that allow details. Other displays do not offer the page.
- Island puts an item back on the clipboard only when the user picks it. It never pastes, types or opens a link by itself.
- Nothing is logged, sent or included in a diagnostic export.

Encryption for the Windows account protects a copied or stolen file. It does not protect against other programs the same user runs.

## Calendar link decision

An .ics link gives anyone who has it the whole calendar, so it is treated like a password.

- Off by default. Island contacts the link's own server and nobody else, and opens no listening port.
- Only `https` and `webcal` links are accepted, and `webcal` is fetched over https. Redirects to plain http are refused. No cookies, stored sign-ins or account names are sent.
- Settings shows the server name, never the full link. Errors shown or logged never contain the address.
- Answers are limited to 8 MiB and 30 seconds. Island asks again every 30 minutes while the feature is on, and less often after failures.
- Event notes, places, people and links are ignored. Event titles are details.

## Music player decision

YouTube Music and Spotify run in Microsoft Edge WebView2, the engine that is part of Windows 11. Each page runs in the processes of that engine, and in a window of its own that lies on the card, because websites are code from someone else.

- Off by default. Only a click on a player or on an own website on the card opens one. Only this feature, lyrics, weather and the calendar link use the network.
- Island itself does not read, change or script the pages. The ad blocker below does, for users who switch it on. Island sees the address, whether there is sound, and what any player tells Windows: title, artist, artwork and position.
- Pages cannot use the microphone, camera, location, notifications, clipboard or files, cannot download and cannot open other apps. Passwords and form entries are never saved. Developer tools are off.
- The window opens `https` addresses only. Signing in can lead through other companies' pages, so any host is allowed and the top bar names it. Links that ask for a new window go to the user's browser, only after a click.
- The user signs in on the website itself. Island never sees a password. Cookies stay in Island's folder, apart from those of any browser. Other programs the same user runs could read them, as with any browser.
- Websites the user adds follow the same rules in a second window, so opening one does not stop the music. Only displays with details show their buttons or open them. Both windows share one folder of cookies. Before a site is opened, Island never contacts it, not even for its icon.
- **Clear now** in Settings stops both windows and deletes that folder. So does uninstalling, when you let it delete your settings.
- The websites and the engine follow their own privacy terms. The engine checks addresses with SmartScreen and can send Microsoft diagnostic data. Its crash reports are switched off.

### Ad blocker decision

Off by default. For users who switch it on, Island gives the engine uBlock Origin Lite, an open ad blocker (GPL 3) that many browsers offer in their stores.

- Island does not contain or pass on the program. It downloads the published file from `github.com/uBlockOrigin/uBOL-home`, only over https, without cookies, an account or its own name.
- The file is used only when its address, version, size and SHA-256 match what that project's release says. This catches a damaged or swapped file. It does not protect against someone who takes over the project, the same as with any browser extension that updates itself.
- Island asks for a newer release when a web window opens, at most every three days. A window keeps the copy it started with.
- The blocker can read and change every page in Island's web windows, also signed-in ones. It cannot reach the user's browsers, other programs or files.
- YouTube's terms forbid ad blockers and YouTube can refuse to play. Spotify's rules forbid them too and it can close accounts, so the blocker rests while a Spotify page is the one Island opened. Settings says both. Anyone who passes Island on should look at these terms first.
- Switching it off takes it out of the engine and deletes the copy.

## Sign-in startup decision

Island can start at sign-in through one `Run` value for the current user. It is off by default, is written only after the user turns it on in Settings, needs no administrator rights and is removed when Island is uninstalled. There is no service or scheduled task.

## Release review

On 1 January 2027 the owner chose to publish the source and version 0.3.0 before this review was complete. The setup is unsigned, and its download page says so. The open points below still apply.

- [ ] Run the app as a normal Windows user and verify all basic monitor operations.
- [ ] Check with a password manager that its passwords never appear in clipboard history.
- [ ] Verify no network listener, background service or startup entry exists without a corresponding documented decision.
- [ ] Confirm other-user, remote and wrong-session pipe tests fail closed.
- [ ] Verify local notification hooks neither block nor approve work.
- [ ] Check no hidden display receives sensitive content through a tooltip, preview or accessibility label.
- [ ] Exercise uninstall, disconnect, upgrade and configuration recovery on a test account.
- [ ] Choose an authenticated release channel, document publisher identity and sign distributable builds before public release. Never instruct users to disable security controls.
- [ ] Record residual risks, including same-user spoofing of informational events, accidental exposure before display changes and unverified provider versions.
