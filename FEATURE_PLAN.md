# Feature plan for M6-M11

This is the build plan for feature parity with NotchPixel. [ROADMAP.md](ROADMAP.md) holds the order and the tick boxes. Island copies the idea of a feature, never code, name, artwork or wording.

API notes marked **check** come from general knowledge and must be confirmed against current Windows documentation, with a small trial, before the ticket starts.

## Rules for every feature

1. **Off by default** if it reads personal data, uses the network, records anything or changes Windows. The user turns it on in Settings.
2. **Private displays stay private.** Song titles, clipboard text, file names, notifications and calendar entries count as details. A counts-only, mirrored or unconfirmed display shows a neutral form or nothing.
3. **Hidden means hidden.** Lock, Hide all and fullscreen hiding apply to every new view.
4. **No focus stealing.** A feature may open only from hover, click or a shortcut.
5. **Idle cost.** Use Windows events instead of polling. Timers run only while something visible needs them. The idle targets in [TEST_PLAN.md](TEST_PLAN.md) still apply with a feature switched on.
6. **One owner per service.** Displays share one source of data, as tasks do now.
7. **Done** means automated tests, a check in the real app, updated docs and an entry in [STATUS.md](STATUS.md).

Size: **S** is a small change, **M** a normal ticket, **L** several commits, **XL** a project of its own.

## M6 · Everyday island

### I-27 · Now playing (M)
- **You see:** artwork, title, artist, previous, play/pause, next and a seek bar at the top of the card. With no active task, the small island shows the song title.
- **Built with:** Windows' media session manager (`GlobalSystemMediaTransportControlsSessionManager`), which reports any app that shares media with Windows.
- **Setting:** `nowPlaying`, off by default.
- **Privacy:** other displays show "Media playing" and the buttons, with no title, artist or artwork. Nothing is stored.
- **Done when:** controls work with one browser and one music app, titles never appear on a restricted display, and closing the player removes the row.

### I-28 · Quick controls (L)
- **You see:** volume, output device, brightness, Wi-Fi, Bluetooth and power plan in the card.
- **Built with:** Core Audio for volume; WMI for the laptop screen and DDC/CI for monitors that support it; `Windows.Devices.Radios` for radios, which allowed an unpackaged app on 30 December 2026; documented power scheme calls.
- **Limits:** Windows has no documented way to switch night light, focus or the default audio device. Those open the matching Windows page instead. A monitor cannot report its own buttons. Following the brightness keys relies on a power setting that is in the Windows SDK but not on its documentation page.
- **Done when:** each control follows changes made elsewhere, and an unsupported monitor hides its slider.

### I-29 · Microphone (M)
- **You see:** a shortcut that mutes the microphone, a muted notice with one-click unmute, and a dot while an app uses the microphone or camera.
- **Built with:** Core Audio capture endpoints. The in-use sign relies on registry data Windows does not document. Checked on Windows 11 build 26300 on 30 December 2026. If the layout changes, the sign stops appearing.
- **Limits:** a mute switch on a headset can be separate from Windows and is not seen.
- **Done when:** the state shown always matches Windows, including after a device is unplugged. A wrong "muted" sign blocks release.

### I-30 · Shortcuts and position (M)
- **You see:** a box in Settings that records a new shortcut and says when another app uses it. Hover delays, corner roundness, distance from the top, and the island on the left or right side.
- **Built with:** the existing shortcut and placement code. Side placement needs new geometry rules and fixtures.
- **Done when:** the conflict notice disappears after choosing a free shortcut, without a restart.

### I-31 · Looks (M)
- **You see:** more themes, a notch shape that touches the top edge, glass effects and font choice.
- **Limits:** the current transparent window cannot use the Windows blur material (**check**), so glass may need a different window type. Try this on integrated graphics first.
- **Done when:** text contrast stays readable in each theme, and high contrast still wins.

## M7 · Files, clipboard and time

### I-32 · Shelf (M)
- **You see:** drop files on the island, then drag them out elsewhere.
- **Built with:** standard Windows drag and drop. The shelf keeps references, not copies, and never deletes the original.
- **Privacy:** file names are details. The list clears on exit unless the user keeps it.

### I-33 · Clipboard history (L)
- **You see:** recent text, links, pictures and files, with pins, search and snippets.
- **Built with:** the clipboard change event. Items marked by password managers as excluded are skipped.
- **Privacy:** off by default. Unpinned items stay in memory for at most ten hours. Pinned ones are encrypted for the Windows account. One button clears it. The rules are in [SECURITY.md](SECURITY.md).

### I-34 · Timer, reminders and calendar (L)
- **You see:** a countdown in the small island, reminders with snooze and repeats, and the next event.
- **Built with:** a local store. The calendar reads one .ics link the user pastes.
- **Privacy:** an .ics link works like a password, so it is encrypted and never logged.

### I-35 · Screenshot, recording and colour picker (L)
- **You see:** shortcuts for each, with files saved in Pictures and Videos.
- **Built with:** a screen copy (`BitBlt`) for still pictures. Recording: Windows Graphics Capture into `MediaTranscoder`, H.264 at up to 30 frames a second, without sound. A trial on 30 December 2026 recorded a window from this unpackaged app without the picker. Microsoft documents hiding the yellow border only for packaged apps, so the border stays on.
- **Built so far:** all three. A real display has not been recorded in a check yet.
- **Privacy:** recording always shows a visible sign on every display and can be stopped from any of them.

## M8 · Widgets and notifications

### I-36 · Widgets (L)
- **You see:** clock, world clock, weather, to-do, notes, countdown, batteries, PC stats and others, in the card or on the desktop.
- **Order:** offline widgets first. Weather comes next, with a chosen place rather than automatic location.
- **Built so far:** the overview on the card with clock, battery, network and PC load, and the same at rest in the small island. Weather for a chosen city on Home. World clocks were built and removed again at the user's request. A Notes page with a to-do list and a note. The Home page can also sit on the desktop. Still open: batteries of headsets and other devices.

### I-37 · Windows notifications (L)
- **You see:** notifications in the island, one list, and rules per app.
- **Limits:** checked on Windows 11 build 26300: an app without a package may read notifications, and only the event for new ones is missing. A change of Windows' notification file is the sign instead.
- **Built so far:** new ones on the island, and a list of apps whose text stays hidden. Still open: one list of past ones, and more rules per app.
- **Privacy:** notification text is a detail and stays in memory only.

### I-38 · Lyrics and web drawer (L)
- **You see:** synced lyrics under the song, and pinned sites in a drawer.
- **Built with:** LRCLIB for lyrics and WebView2 for sites.
- **Built so far:** YouTube Music and Spotify on the card itself. The music goes on after it closes, and the music page controls it. Synced lyrics follow the song under it. Up to six sites the user chooses open the same way.
- **Privacy:** lyrics send the title and artist to LRCLIB, so they have their own switch.

## M9 · Games and streaming

### I-39 · Game strip (XL)
- **You see:** CPU, GPU, RAM, network, temperature and FPS over borderless games.
- **Limits:** FPS needs Windows event tracing, which usually needs administrator rights or a special group (**check**). Many temperatures need a vendor library or driver. Start with CPU, GPU, RAM and network.
- **Rule:** never inject code into a game.
- **Built so far:** the strip with processor, graphics, memory, network speed and, where Windows offers it, temperature. No FPS. It shows over every full-screen app, not only games.

### I-40 · Stream tools (L)
- **You see:** Twitch and YouTube chat and the OBS recording state.
- **Privacy:** the OBS password is encrypted. Chat text is untrusted input.

## M10 · Phone and coding agents

### I-41 · Send to phone (L)
- **You see:** a code to scan, then files download over the same Wi-Fi.
- **Security:** this opens a network listener, which Island does not have today. It needs a written decision first: only while the code is visible, a random one-time address, only the chosen files, and a stop after a time limit.

### I-42 · Phone remote (XL)
- **You see:** the phone as trackpad, music remote and launcher.
- **Security:** a phone could control the PC, so it needs pairing, encryption, a list of allowed phones and a separate review. It also needs its own phone app.

### I-43 · Agent sessions (L)
- **You see:** a timeline and usage for Claude Code sessions.
- **Built:** connecting with one click, when each task worked and waited, and totals since Island started. Usage would mean reading session files, so it is not built.
- **Rule:** status stays read-only. Replying, stopping or approving from Island needs a new decision, because [SECURITY.md](SECURITY.md) forbids it today. Codex is not planned.

## M11 · Taskbar and wallpaper

### I-44 · Taskbar and Start menu (XL)
- **You see:** a replacement taskbar on each display, with pinned and open apps.
- **Limits:** Windows has no supported way to replace its taskbar, so updates can break this.
- **Built:** the taskbar, as a window that lies over the one of Windows. The Start menu stays the one of Windows.
- **Rule:** the Windows taskbar is only made see-through, only below a bar of Island's own, and only while a separate guard process runs. The guard gives it back when Island ends in any way. Windows keeps reserving its room.
- **Missing:** numbers and flashing on apps, moving and pinning, jump lists, the keyboard, and icons near the clock other than behind the arrow. A right-click shows the original for 30 seconds.

### I-45 · Live wallpaper (L)
- **You see:** a video behind the desktop icons, paused when covered, in games or on battery if chosen.
- **Limits:** it relies on undocumented desktop windows (**check** on the current Windows version).

## Build order

1. I-27 music, I-30 shortcuts, I-29 microphone, I-28 quick controls, I-31 looks.
2. I-32 shelf, I-34 timer and reminders, I-33 clipboard, I-35 capture.
3. I-37 and I-38, then the package type (I-24) and I-36.
4. I-39, I-40, I-41, I-43.
5. I-45, I-44 and I-42 last, because they carry the most risk.

Unfinished checks from M1-M5 stay open in [STATUS.md](STATUS.md) and are not waived by this plan.
