# Implementation status

**1 January 2027.**

## Issue #2 · Notch, task strip and shared board

Reviewed code commit `73f80dbb3ec54dd925c4613f006035c3abb90e87`, based on `a6a25ff`. The checks below ran on the matching source tree in Linux x64 with .NET SDK 10.0.405. The Windows results elsewhere in this file are from earlier builds.

- Restored with `dotnet restore Island.slnx -p:EnableWindowsTargeting=true --disable-parallel -m:1`.
- `dotnet build Island.slnx -p:EnableWindowsTargeting=true -c Release --no-restore -m:1` compiled all six projects with zero warnings and errors.
- `dotnet test tests/Island.Core.Tests/Island.Core.Tests.csproj --configuration Release --no-build` passed all 430 tests. Coverage includes independent review and unread counts, strip geometry at 100% and 150%, explicit placement overrides and the settings round trip.
- Windows tests compiled only on Linux. After merging with `5cc1bf9` as `2fb2620`, all 126 window tests and 436 core tests passed on Windows. Pictures drawn off screen in dark and light, with made-up tasks and music, were reviewed for all three styles. Two flaws in the strip: longer notices are cut, and Active can keep its word while Review shortens to a symbol. The new cases cover an attached music card, redaction, a stationary Tasks button, the counts-only board and loss of a personal route during fullscreen use.
- Still to verify on Windows with fabricated content: live before/after captures, display transitions, focus, Narrator, high contrast, 200% text, resource use and alert latency. No new hardware or performance measurements are claimed. Follow the Issue #2 section of [TEST_PLAN.md](TEST_PLAN.md).

The fixed strip is opt-in. Floating remains the existing default and Attached notch is selectable in Appearance and startup. Leave #2 open for Windows evidence and the choice of default.

## Environment

Windows 11 Pro 10.0.26300 x64, .NET SDK 10.0.405, Intel Iris Xe. Two extended displays: 1920 x 1080 at 125% (primary) and 1920 x 1080 at 100% on its right.

## Tickets

| Ticket | State |
|---|---|
| I-01 Solution, I-02 Geometry, I-03 Fake display feed | Done |
| I-04 Lifetime | Implemented. Tray menu clicks and Explorer restart not checked. |
| I-05 Display probe | Implemented. Clone detection is unit-tested only. |
| I-06 One overlay per screen | Implemented and observed on both displays. |
| I-07 Reconciliation | Implemented. Tested with fake snapshots, not with real display changes. |
| I-08 Interaction | Hover, click and single expanded card implemented. Not checked by hand. |
| I-09 Preferences | Implemented. Undo and live preview not checked by hand. |
| I-10 Display settings | Implemented. The unsaved-display view was inspected; saving and editing a display was not. |
| I-11 Protection | Presentation hide, lock and per-display fullscreen hiding implemented. Redacted diagnostics are limited to the settings screen. |
| I-12 Accessibility | Shortcuts, task window, high contrast palette and non-colour waiting cue implemented. Narrator, keyboard-only and 200% text not checked. |
| I-13 Reducer, I-14 Router, I-16 Stress | Done with fake displays and a fixed clock, plus a two-display run. |
| I-15 Task UI | Implemented. Open source, Mark read and Dismiss were not clicked in the running app. |
| I-17 Status receiver | Implemented. Other-user, other-session and remote rejection not tested on real accounts or machines. |
| I-18 CLI and wrappers | Done. The Laravel and Next.js scripts are thin callers of the tested `island-run.ps1` and were not run against real projects. |
| I-19 Provider correlation | Done with fixtures. |
| I-20 Codex | Parser and fixtures only. Disabled in the app: no installed version has been verified. |
| I-21 Claude Code | Connected with approval and run in six real one-shot sessions. A real permission prompt, tool denial, interrupt and API failure are not tested. |
| I-22 Adapter controls | `island claude` previews, connects and disconnects. No version check yet, Settings shows when Claude Code last reported since Island started, not whether its hooks are installed. |
| I-23 Performance | Script and results below, measured before the redesign. Launch after sign-in still open. |
| I-24 Packaging | One unsigned setup file with .NET inside, for the current user: install, upgrade, going back by running an older setup, uninstall from Windows' list of apps. Own icon in the programs, near the clock and in the setup. Tried in test folders on this PC only: no clean PC, no older version, no real sign-in and no emergency recovery test. It replaces the zip with scripts. |
| I-25, I-26 | Not started. |
| I-27 Now playing | Implemented and unit-tested. The open card has not been checked in the real app with a player. |
| I-28 Quick controls | Volume, brightness, power plan and Windows page buttons implemented. Wi-Fi and Bluetooth switches were never pressed for real. Choosing an output device is not built: the Sound button opens Windows' page. |
| I-29 Microphone | Mute button, shortcut and in-use sign implemented. The in-use sign has not been checked with a real app. |
| I-30 Shortcuts and position | Shortcuts can be changed in Settings. Recording one by keyboard was not tried by hand. Side positions can be chosen in Settings for a saved display. They were tested and inspected as pictures, not in the running app. Hover delay and roundness can be set only in the settings file so far. |
| I-31 Looks | Redesigned card, Tasks window and Settings, music colours from the cover, three island styles and the frosted surface. All can be chosen in Settings except the corner roundness. |
| I-32 Shelf | Implemented, with a page and a switch in Settings. Tests raise the drag events themselves. No file has been dragged from or to Explorer yet. |
| I-33 Clipboard history | Implemented, with a page and a switch in Settings. Not tried with the real clipboard, a password manager or a picture from a browser. |
| I-34 Timer, reminders and calendar | Implemented, with a page, a window for new reminders and a Settings section. No real calendar link has been tried, and the reminder window has not been opened in the running app. |
| I-35 Screenshot, recording and colour picker | Screenshot and colour picker implemented and tested with made-up pictures. Neither has been checked on a real screen, by mouse or by shortcut. Recording is implemented with a sign on every island, tiles, a shortcut and a tray entry. No real display has been recorded yet. |
| I-36 Widgets | Part built: the Home page and the resting island with clock, battery, network and PC load. Weather, to-do, notes and the desktop widget are built. Device batteries are not. |
| I-38 Lyrics and web drawer | Part built: YouTube Music and Spotify in a window of Island's own, and synced lyrics. Other sites are not built. |
| I-39 Game strip | Part built: processor, graphics, memory, temperature where offered, and network speed over full-screen apps. No frame rate, and not tried with a real game. |
| I-43 Agent sessions | Part built: timelines and totals of time. Usage is not built, and replies or stopping a session need a new security decision. |
| Others in M7-M11 | Not started. |

M1, M2 and I-15 tickets stay unticked in the roadmap until their hardware checks are recorded.

## Evidence

- Debug and Release builds: no warnings or errors.
- `Island.Core.Tests`: 512 passed, including G01-G17 and R01-R16. `Island.Windows.Tests`: 155 passed. None skipped.
- Real executable, scripted run: both islands at the exact expected rectangles, PerMonitorV2 active, foreground window unchanged, second launch exited and opened Settings, close request exited with code 0.
- Real executable, M2 scripted run with simulated input: a topmost borderless window on display 2 hid only that island, which returned afterwards. A borderless window behind a maximised one hid nothing. Presentation hide closed the task window and survived a restart. Island never became the foreground window at startup.
- A real shortcut conflict (Ctrl+Alt+Shift+I) was reported in Settings.
- Real executable, M3 scripted run with fabricated tasks: three alerts, each on one display only, without taking focus. Display 1 was allowed details and showed project names. The task window dropped them when moved to display 2, which allows counts only.
- That run exposed settings toggles that ignored assistive technology. Fixed, with a regression test.
- Receiver tests: 100 concurrent senders, 8 stalled clients, oversized frames, a pipe name already taken, an attempt to add a second server, and access rules limited to this logon.
- Real executable, M4 scripted run with fabricated input: a failing and a passing wrapped command, then an agent turn that waited and finished. One banner each, no focus taken. The wrapper kept exit code 3 and its output. Hook calls printed nothing and took 68-98 ms. Island owned no network sockets, and no task data reached its settings folder.
- Real Claude Code sessions: one with Island closed and five with it open. All exited with code 0. Each of the five showed a banner, and in the four timed runs it came within 0.6 s of the first `Stop` event. Connecting kept every other setting and made a matching backup.
- The user reported both screens working in normal use on 30 December 2026. No individual manual check was itemised.

## Issue #1 review

Commit 4de516b, with a follow-up from a code review. Each new test in 4de516b was also run against the old behaviour and failed there. The build and both test suites pass in Release with the commands in the issue.

| Item | Evidence | Still open |
|---|---|---|
| 1 Move or resize | Unit test. Screen capture of display 2 during 180 programmatic moves: 0 of 849 frames showed details, against 11 of 835 with the old code, and 0 of 876 after the resize fix. Real app at 125% and 100%: names hidden across the edge, on display 2 and after Win+Shift+Right, and shown again on display 1. That run found and fixed a window that grew 25% per round trip. | Mouse drag, 150% scaling and disconnecting while open, by hand. Hiding details as soon as any rescan starts was reviewed but has no automated test. |
| 2 Partial display query | Injected paths in both orders, recovery to mirror and then extend, bounded retry. Real Extend, Duplicate, Extend with names allowed on the laptop: one island while mirrored, and none of 301 accessibility-tree checks after the switch found a name. Afterwards the layout and saved profile were unchanged and names showed only on the laptop. | A real query failure; it was only simulated. Screen capture during the switch. |
| 3 One outcome per turn | The four sequences in the issue, a forgotten session, and a turn whose ID arrives late. A real Claude Code session sent its ID on every event. | - |
| 4 Obsolete waiting alerts | The timeline in the issue, second wait, display loss, late receipt. | - |
| 5 Idle task lists | No timer, rows or source checks with 50 finished tasks and no open list. | - |
| 6 Claude Code status | Off, unavailable, listening and received, through a second enablement. | - |
| 7 Measurements | Script validates counters, saves samples and checks the display of each alert. Tried with a 260 DIP width. | 150% scaling is not available here: this PC uses 125%. |

## Performance

Release build, Core i7-1185G7, 60 Hz, two extended displays, plugged in, High performance plan. The PC was in normal use, not still as the plan asks.

| Measure | Goal | Result |
|---|---|---|
| Idle CPU, whole machine, before the issue #1 changes | under 0.5% | mean 0.065%, highest second 2.3%, 600 samples |
| Idle with motion (fc54ef1), Claude Code on, 2 runs of 600 samples | under 0.5% | mean 0.135% and 0.021%, p95 0.39% and 0.19%, highest second 9.4%. Builds and other work ran during the first. A third run was stopped when Windows ran low on memory |
| Idle, Claude Code on, 3 runs of 600 samples (5494832) | under 0.5% | mean 0.097%, 0.081% and 0.082%, p95 0.39%, 0.20% and 0.39%, highest second 8.2%. Builds ran on the PC at the same time |
| Idle, Claude Code off, 3 runs of 600 samples (5494832) | under 0.5% | mean 0.010%, 0.101% and 0.014%, p95 0%, 0.39% and 0%, highest second 10.2%. Private working set p95 49, 52 and 63 MiB, peak 67 MiB. Builds ran on the PC at the same time |
| Private working set, the three runs with Claude Code on | under 120 MiB | median 62, 49 and 53 MiB, peak 85 MiB. Handles rose within a run, by up to 85, but did not build up from one run to the next |
| Private working set, the two fc54ef1 runs | under 120 MiB | median 64 and 58 MiB, peak 79 MiB |
| Private working set, first run above | under 120 MiB | median 47 MiB, peak 55 MiB |
| Warm launch, five times | 2 s | median 0.84 s, slowest 0.98 s. An earlier set had one at 2.06 s |
| Alert, send to pixels changed, 100 events | under 250 ms p95 | 96 counted: median 36 ms, p95 56 ms, slowest 1150 ms. None on the wrong display. Two had no detected pixel change and two found the island busy |
| Warm launch, five times (5494832) | 2 s | median 0.70 s, slowest 0.71 s |
| Alert, send to pixels changed, 100 events (5494832) | under 250 ms p95 | 97 counted: median 37 ms, p95 51 ms, slowest 73 ms. None on the wrong display. Three found the island busy or hidden |
| Duplicate and Extend, 20 real switches (5494832) | correct within 2 s of the last change | 20 of 20 correct: median 236 ms, p95 292 ms, slowest 349 ms. Windows itself took up to 500 ms before that. Handles 540 to 554, window objects 40 to 42 |
| Hover, first visible change after the 220 ms delay, 50 entries (5494832) | under 100 ms p95 | median 46 ms, p95 63 ms, slowest 84 ms, none missed |
| Shortcut to Tasks window visible and composed, 100 times (5494832) | - | median 38 ms, p95 40 ms, slowest 49 ms |
| One hook process, separate from Island (5494832) | - | median 60 ms, p95 66 ms |

## Everyday island (M6)

- Real app, Release build, two displays, top-edge shape with the frosted surface: an accessibility client opened the card, pressed the Controls tab and closed it. The card and the controls page drew correctly in pictures of Island's own window. With the current Windows client, Island never became the active window, also with the default look. With the older .NET client it did become active when the card opened. The cause is probably that client, but this is not proven. A real mouse click has not been tested.
- Recording engine outside the app, on a small window made for the check: 2.5 s of moving and still picture gave a 2.5 s H.264 file, stopping took about 40 ms, and closing the window ended the file cleanly. No display has been recorded.
- Real app, Release build of `cc11b7e`, every feature on, attached and frosted, two unsaved displays: Tasks, Time, Shelf and Controls opened through assistive technology and drew correctly on one display. The active window never changed. The Clipboard page was absent, as it should be without details. Nothing was started, dropped or copied.
- Real app, Debug build: the mute shortcut message muted the one microphone, both islands showed the sign, and one click on the sign turned it back on. Starting Island and using the shortcut did not take focus. With music playing, islands that show counts only did not name the song.
- Island's own code on this PC's hardware, outside the app: volume, sound on and off, power plan, and brightness on both the laptop and the monitor. Changes made in Windows were followed too. Everything was put back to its earlier value.
- That run found that laptop brightness could be read only once per process. Fixed, with a regression test.
- Setup, 50 MB, 164 MB installed: a test build installed in 10 s, installed again over itself, and its reporter connected a made-up Claude Code folder. Uninstall removed only its own programs, shortcut, sign-in entry and hooks, and the made-up data it was asked to delete. It stopped, changing nothing, while Claude Code's file could not be read. The installed copy ran, showed one island and was closed by the uninstaller. The final setup file was installed and uninstalled once too, and the real Claude Code settings, sign-in entry and Island data were the same afterwards.
- The setup's three pages were photographed on a hidden desktop, dark only. Not run: the light look, the uninstaller's questions by hand, a PC without .NET, an upgrade from an older version, Smart App Control, and the icon near the clock by eye.
- Fixed on the way: uninstalling cleaned one Claude Code folder, while the Connect button writes to all of them.
- The redesigned card, Tasks window and Settings were inspected as pictures drawn by the app's own windows with made-up content: dark, light and the high contrast palette, at full and narrow width, and Settings at double text size. Tests check that each page is exactly as tall as its content.
- The top-edge shape and the frosted surface were inspected the same way over four made-up wallpapers, dark and light. They have no switch in Settings yet.
- Still weak in those pictures: at double text size, section headings and small descriptions in Settings keep their size. At 280 DIPs wide, long song titles are cut early.
- A window that was created while the islands were hidden, for example by docking while locked, leaves two drawing objects behind when it closes. This is older than the redesign and closing it differently did not help. Windows allows 10,000 per program.
- Known problem: clicking the island through an accessibility tool makes Island the active window. A click with a real mouse has not been checked.

## Files, clipboard and time (M7)

- The real clipboard reader was run in a separate Windows station with its own clipboard, never on the user's. Text, files and pictures came back whole. Content marked with any of the three exclusion marks was skipped, and text over the limit was skipped rather than cut.
- Calendar tests use made-up answers and never reach the network.
- The pages were drawn off screen with made-up content, floating and attached, dark and light, at 460 and 280 DIPs, and a selection of the pictures was reviewed. Known flaw: at 120 DIPs the small island cuts “Timer finished”.
- Not run: a real password manager, a real calendar link, a picture copied from a browser.

## Home page and new design

- New slate colours, a Home page, a sound wave, clipboard cards and a resting island with battery, time and network, after a concept picture supplied by the user. Icons, code and wording are our own.
- Drawn off screen with made-up content and reviewed: every page attached at 460 DIPs in dark, light and the high contrast palette, Home at 280, the floating card in dark, and the resting island from 120 to 240 DIPs.
- Island's own code on this PC, outside the app: battery, network, processor, memory, graphics and drive space gave believable values, about 1 ms for each reading. Windows gives the temperature only to administrators here, so the drive is shown instead.
- Real app, Release build of `f38f07d`, attached and frosted, two unsaved displays at 125% and 100%: Home opened on both, and Time, Shelf, Controls and Tasks on the first, through assistive technology. All drew correctly, the active window never changed, and no names were shown.
- Same run, whole machine, single short samples: 0.013% CPU over 15 s with Home open on each display, 0.000% over 15 s at rest. Private memory 92 to 121 MiB, so it can pass the 120 MiB goal. After a start, Island is busy for about 35 s, up to 5.7% in one 5 s sample. The cause was not examined, nor whether earlier builds did the same.
- One layout test, `New_pages_fit_and_every_tab_can_be_hit`, failed twice in many hundreds of runs. The second time it showed that Windows reported no shape for the window, although Island never removes one. 169 further runs under load did not repeat it, and the cause is unknown. Island now puts a missing shape back whenever it places a card, and the test says whether the shape or the reading was at fault.
- Known limits: at 168 DIPs the sound wave does not fit beside battery, time and network. It fits from about 200. At 280 DIPs long task and event names are cut, and Home scrolls on a display with counts only.
- Not run: the wave with real music, temperature on a PC that offers it, a PC without a battery, Narrator, 200% text, high contrast switched on in Windows, the Clipboard page in the running app, the full performance plan.

## Black surface and spring motion

- From a specification supplied by the user for a notch on macOS, applied to this Windows app: a pure black surface, spring motion, a wider small island while something goes on, and moving bars while music plays. Clicks already passed through everything outside the drawn shape, and sizes already came from each display.
- Tests: the curve, the wider island on both kinds of display, the line only while open, readable colours, light theme, and a click region that matches the card at rest.
- Own windows with made-up content, Debug build, attached and black on one display at 60 Hz: 20 opening and closing motions drew 21 frames each on average, median 16.7 ms apart, p95 36 ms, longest 61 ms. The small bars used 0.41% of the whole machine at 20 pictures a second. They now draw 11.
- Real app, Release build of `de3083b`, attached and black, two unsaved displays at 125% and 100%: Home opened on both, Time and Controls on the first and Tasks on the second, through assistive technology. The active window never changed. 0% CPU over 10 s at rest, 78 MiB private memory.
- Not run: the bars with real music, the wider island in the running app, 165 Hz, the motion on two displays with different refresh rates.

## Music players

- YouTube Music and Spotify open in a window next to the island, without a browser. Settings: `musicPlayer`.
- Ads can be blocked in YouTube Music and on the user's websites. Settings: `blockAds`, off by default. Trial with a throwaway profile, no account and the engine's sound off: four songs in YouTube Music came with 3 or 4 ad slots each and one played an ad. With uBlock Origin Lite 2026.1228.1533 all four had 0 slots and started directly. It works after a restart, and switching it off or taking it out brings the slots back at once. A page opened in the same moment as the copy is added still has its ads, so Island waits 2.5 seconds the first time. Not checked: a signed-in account, and whether YouTube refuses to play after a while.
- The small island goes through running tasks, the timer, the song and the time. Settings: `takeTurns`, on by default.
- Trial before building, with WebView2 159.0.4402.78, a throwaway profile, no account and the engine's sound off: YouTube Music played a song, went on while its window was hidden, and appeared in Windows' media controls with title, artist, picture and position. Pause, play and next worked from there. Spotify's page loaded, and the copy protection it needs (Widevine) was available. Without an account it plays nothing, so **playback in Spotify is not proven**.
- Tests use a made-up browser: the page with and without a song at two widths, no offer on mirrored displays, music after closing, unloading after silence, one player at a time, the address while elsewhere, failures and trying again. Core tests cover allowed addresses and the window's place at 100%, 125% and 150% on every edge.
- The real window with the real websites, off the screen and silent: first content after 1.1 s and 0.4 s, `http` and local files refused, the active window unchanged, stored data deleted 0.6 s after closing.
- Real app, Release build of `f412cf0`, attached and black: the Music page and its YouTube Music button were pressed through assistive technology. The window opened centred under the island at 125% and showed the website, and its Close button hid it. The active window never changed, so taking the keyboard after a real click is unproven. The engine used 448 MB of private memory in 7 processes, Island itself 104 MB.
- Not run: signing in to either service (Google can refuse sign-in inside other apps), audible sound, song changes over hours, media keys, a page that crashes, 150% scaling, Narrator, lock and mirroring with the window open.

## Websites on the card

- YouTube Music, Spotify and the user's own websites fill the card instead of opening a window next to it. A transparent window cannot hold a web page, so the website keeps its own window. It belongs to the card, lies exactly on the page area, and comes and goes with it. With the task strip there is no card, so it still opens next to it.
- Tests use a made-up browser: the place on the page at two widths, a wider player, an alert that takes room below, another tab, the close button, lock, a display that disappears while the song goes on, the pointer on the website and away from it, the keyboard going there and back, recording, and the card growing without a jump.
- Real app, Release build of `210068f`, one display at 125%, the button pressed through assistive technology: the website's window was on the page after 0.6 s, 600 by 809 pixels inside the island's 640 by 900. It then closed after a moment, because the pointer had never been on it. Now it waits until the pointer leaves, which only a test has checked.
- Not run: signing in, the real pointer leaving the website, a real click into it, how it looks in the running app, 150%, Narrator.

## Player and square tiles

- After screenshots from the user: Music is the first tab and the page a card opens on. The page is a full player with a progress wave, time left and volume, and has the colours of the cover on every surface. Home is made of squares.
- Both of the user's displays hide names, so the page only said "Media playing". Songs now have a switch of their own: **Show songs** on the page, or Settings → Music. Setting: `songsEverywhere`.
- Tests: where songs may be named for every kind of display, that nothing else is named with them, the volume alone being opened and let go, the black notch taking the cover's colours and giving them back under a light theme, square tiles and full rows, and the card taking a new height when a song starts. Pictures were reviewed in black at 460 and 280 DIPs.
- Real app, Release build, attached and black, 125%, on a display that hides names, with a silent made-up song in Windows' media controls: the card opened on Music with title, artist, cover, its colours, the time and the volume, and paused the song. The small island named it 0.4 s after it started, five times out of five. One earlier try missed it. That was the first start of a freshly built test program, which is the likely reason. YouTube Music opened from the page and listed songs without an account.
- Not run: the volume slider on real sound, 150%, Narrator, a song played in Island's own player by the user.

## Game strip

- One line of numbers in a corner over any full-screen app. Off by default. Settings: `gameStrip`, `shortcuts.gameStrip`. An ordinary window that passes clicks through. Nothing is loaded into a game.
- Tests: only over a covered display, lock, Hide all, a pending display change, mirrored displays, the shortcut, working without Home, no measuring while hidden, the same width for all numbers, clicks reaching the window below, and the speed of the busiest adapter instead of a sum.
- One reading takes 1.4 ms on this PC, 7.8 ms before the list of network adapters was kept for 30 s. That is 0.016% of the whole machine at one reading every two seconds. The cost of drawing over a game was not measured.
- Real app, Release build of `55e863a`, two displays at 125% and 100%, with an empty borderless window as the stand-in for a game: the strip appeared 12 DIPs from the top right corner at 125% and the island made room. The pointer did not see it, the shortcut's message hid and showed it, and it went away with the window. On the other display the stand-in lay behind another window, and nothing appeared, as intended. The active window never changed.
- Not run: a real game, exclusive full screen, the strip in the running app at 100% or 150%, the shortcut pressed on a keyboard, high contrast.

## One card

- One main page instead of Music, Home and Tasks: the song, what is going on and the overview. Tabs, tools, players and dials are symbols with their names in tooltips and for assistive technology. Three task rows, the rest and the timelines open in place.
- Notices say the news in bold, with the state and the tool as symbols, and one line more. One about a waiting task stays twice as long and can open the window it came from.
- Displays that hide project names, and displays not saved yet, now say what happens and in which tool. Before, they only counted and led to Settings. Project names still need a click, now on the lock of the card. Mirrored and unconfirmed displays still only count.
- **Connect** on the card and in Settings adds Island to Claude Code's settings in every folder it uses.
- An open card may be 720 DIPs high instead of 440. On a side of the screen a short card moves down far enough to cover the small island.
- Tests: the order of the parts and that it stays while the card is open, more rows and timelines in place, symbols with spoken names, wording for each kind of display, one click to show names, and connecting and disconnecting with made-up settings files in a folder of their own, including a file with comments and a missing program. Pictures with made-up content were reviewed in dark, light and high contrast at 460 and 280.
- Not run: Connect against real Claude Code settings, Narrator on the new page, and a card near its full height at 150%.

## The day and the levels

- The overview is one clock face and four levels instead of a row with the time, tiles and rings. The ring shows when something worked, waited or failed in the last four hours, and events and reminders of the next seven and a half. Pulling around it sets the timer. The levels fill like a glass.
- A row that works has a light along its edge, and a soft light follows the pointer over the edges of the blocks.
- Displays that hide names show when something worked but not in which project, and nothing from the calendar or the reminders except their number. Mirrored and unconfirmed displays show nothing about tasks on the ring.
- Tests: the place of every mark in two time zones, what lies outside the ring, the mark under the pointer, a pull that goes too far in either direction, letting go and giving up, what each kind of display says, squares beside and below the day, water that settles, numbers above or under it, and lights that stop when hidden or when animation is off. Pictures with made-up content were reviewed in dark, light and high contrast at 460 and 280.
- Cost with a song playing, a task working and the card open, drawn by a debug build off the screen for 6 seconds: 7% of one core once settled, and below 1% with animation off.
- Not run: pulling by hand in the running app, Narrator on the clock face, and a real high contrast theme.

## Music first and notifications (I-37, in part)

The song has the first page and the overview the second. Pages open by resting on a symbol. The small island at rest shows only time and network. The Connect row left the card and stays in Settings. New Windows notifications come up as banners, without their text for Slack.

- Modules: `AppNotice`, `AlertCoordinator`, `CardPages` and the settings in Core; `NoticeHub`, `WindowsNotices`, `IslandWindow`, `IslandHost`, `TaskListView` and `SettingsWindow` in Desktop.
- 681 core and 263 Windows tests passed. Pictures of the card, the small island and the banners were drawn off screen with made-up content and reviewed.
- In the running app a made-up silent notification came up on one of two displays, with its app name and text, and the active window stayed active.
- With four made-up silent notifications on Windows 11 build 26300, each arrived once within 0.25 seconds. In six quiet seconds the process used no measurable processor time.
- Windows announces new notifications only to packaged apps. Island watches the change time of Windows' notification file and then asks for the next numbers. If a change brought no new number, one full look follows, at most every 30 seconds.
- Not run: resting on the symbols with a real pointer, a real Slack message, **Go to it** for an app, and Windows' do not disturb. Whether each browser names the website in a line of its own was not checked, so Slack in a browser can show its text there.

## Messages that never came up, and a banner in the app's colours

A user saw Slack's sample notification on the island but not real messages. One fault was found: after a change without a new notification, Island listed all of them, which takes about 2.6 s here, and then threw away every sign of a change from that time. A message in that gap was lost. Now each change after a look gets a look of its own, the slow list waits five seconds, and 40 numbers ahead are tried instead of 12.

- A test with a made-up slow list covers it. The old and the new code then listened side by side on this PC for nine minutes. Two notifications came: the new code had both at once, the old one missed the first and had the second 16 s late.
- The banner has the colours of the app's picture: a glow, spreading rings and a ring that runs down. It was drawn off screen in the black and the dark look and reviewed.
- 678 core and 269 Windows tests passed. One player test failed once while the PC was busy and passed three times after.
- In the running app a silent made-up message came up in the new look on one display, and the active window stayed the same. Not run: a real Slack message, a real pointer and high contrast.

## Island's own taskbar

I-44, the taskbar part. **Use Island's own taskbar** in Settings (`ownTaskbar`, off by default) puts a bar in Island's design over the Windows taskbar on each display. The Windows taskbar is see-through below it, and a guard process gives it back when Island ends.

- New: `BarApps` and `BarLayout` (Core), `AppWindows`, `LiveThumbnail`, `ShellApps` and `ShellKeys` (Windows), `BarWindow`, `BarFlyout`, `BarButton` and `OwnTaskbars` (Desktop). `TaskbarReader` now also reads which apps are listed, without their names.
- Fixed a crash in the build from before: when the free part of the taskbar changed, the island could animate from a place its window no longer reached, and Island ended. A test repeats it, and failed before the fix.
- Fixed a crash in the first live run of the bar: a program that Windows lists by its path came twice, and Island ended after about four minutes. A test with apps that come, go and change places repeats it, and failed before the fix.
- Tests: 693 in Core and 291 on Windows passed. In earlier runs on the same day, the test with a hundred senders took 8.4 s once while the PC was busy, a shortcut test failed once and the reconnect test hit its 30 s limit once. All passed when repeated.
- In the running app on both displays at 125% and 100%: each bar had exactly the place of the Windows taskbar and lay above it, with the islands above the bars. The user saw live previews open. After the start, 0.02 s of processor time in 10 s and 115 MB. The run showed an app without a symbol and an updated app listed twice. Both are fixed, and the bar was looked at again on the first display. The second had a full-screen app then, so its bar was away. The fixed build has run for a few minutes only.
- After the user saw two clocks, the island moved from the far left to the right, beside the time, and shows a small bell instead of its own clock while nothing is going on.
- The island there then got the look of the other blocks, the width of its content, and a sign for each number, after the user found a wide empty block with two bare numbers. Drawn off screen in the black and the dark look and reviewed.
- The user then saw the Windows taskbar come back over the bar with quick settings open. Why it stayed in front is not known: a log showed that it does not change its layer. So `TaskbarVeil` makes it see-through below the bar and `TaskbarCover` runs the guard. In the running app on the first display it was see-through, and back to its first style within a second both after a normal exit and after the process was killed. The guard took 25 MB. A later picture from the user shows the bar in sight with quick settings open. Ending Island together with its guard leaves the taskbar see-through until Island or Explorer starts again.
- The block with the network and the battery now opens Island's own Controls page, or the panel of Windows when that page is off. The page got a list button on Wi-Fi and Bluetooth, and tiles for flight mode, accessibility and the panel of Windows. Flight mode and accessibility open Windows Settings, as no supported way to switch them was looked for. Drawn off screen in two looks and reviewed.
- The user found the icons unclear. Each is now made from the large picture of the app for exactly the pixels it covers, on whole pixels and for each display by itself. Seen enlarged in a picture of Island's own bars at 100% and 125%, on two displays at once. Tests: 699 in Core and 292 on Windows passed.
- Not run by me: real clicks on apps, Start, search, hidden icons, quick settings, clock and show desktop, an Explorer restart, high contrast, Narrator and a taskbar that hides by itself. The Start menu part is not started.

## In the taskbar

At the top the island covers tabs of a browser. A new island style, **In the taskbar**, puts the small island and its banners on the free part of the Windows taskbar, and the card opens above it. It is opt-in and does not change the taskbar itself. I-44, a replacement for the taskbar, is a different thing and stays open.

- New: `TaskbarPolicy` (Core), `TaskbarReader` (Desktop), `OverlayWindow.KeepAbove`, `DesktopObserver.Activated`. Changed: placement, host, coordinator, banner, Settings.
- Tests: 683 in Core and 275 on Windows passed. One more, which reads the real taskbars, was added afterwards and passed with the live check.
- Live check with a test window on the real taskbars at 125% and 100%: island and banner lay on both, the card opened above, and the island went back above a taskbar that a script had brought forward. Reading took 34 to 123 ms. The check found that the reader did not work at all at first, which the made-up tests could not show.
- Also fixed: a desktop widget disappeared when a hidden window of a protected process lay right above the desktop, because Windows refuses a place next to it. Four widget tests failed for that reason, also with the build from before.
- Not run: the style in the running app, a real pointer, clicks on the taskbar and Start, apps aligned to the left, a taskbar that hides by itself, a restart of Explorer and high contrast. Another app that goes on the taskbar in the same place would be covered.

## A wider and lower card

The card is 580 DIPs wide instead of 460, and its pages use the width: the player has one line for the song, times and volume, the overview has lower tiles, and Controls has fewer rows. The music page went from about 230 to 175 DIPs high.

The overview then lost 20 more DIPs, and lists only tasks that wait or failed. Running and finished ones stay in the Tasks window.

- 674 core and 267 Windows tests passed. The new checks cover the size, that no part of the player overlaps another at two widths, and that no power mode is cut.
- Every page was drawn off screen at the usual and the narrowest width and reviewed. Not run: other pointer or display checks in the running app.

Version 0.3.0 and its setup file contain this and the power mode. The setup was built and its hash checked, but it was not installed. The development copy runs as 0.3.0 on both displays.

## Power mode and the Time page (I-28, I-34)

Controls shows which power mode Windows uses and changes it. The Time page has three blocks that look alike, and the world clocks are gone from the card and from Settings.

- Modules: `PowerModeState` in Core, `PowerModes` in Windows, `ControlsHub`, `ControlsView`, `TimeView` and `SettingsWindow` in Desktop.
- On Windows 11 build 26300, plugged in, each of the three modes was set once and read back, and the first one was put back. Island heard each change within 0.7 seconds.
- 674 core and 263 Windows tests passed.
- Both pages were drawn off screen at the usual and the narrowest width and reviewed.
- Not run: the mode on battery, with energy saver on, on an older Windows 11, and with a mode of the PC's maker.

## Writing on the card

- To-dos, the note and new reminders are written on the card. The two windows for that are gone. The shortcut `Ctrl+Alt+I` and **Open island** in the tray menu open the card for the keyboard instead of the Tasks window, which remains for the fixed task strip and displays without room for a card.
- The island can be activated only while someone writes or opened it that way. The rules are in [UX_SPEC.md](UX_SPEC.md) under "Keyboard and focus".
- Tests replace the two calls that move the keyboard, so they never take it from anyone. They cover a click into a text and any other click, the pointer leaving, Escape, going to another text and to another window, a refusal by Windows, lock, mirroring, the shortcut on two displays, unsaved words, and a growing note. Pictures with made-up content were reviewed in dark, light and high contrast at 460 and 280.
- Not run: typing on a real keyboard into the running app, giving the keyboard back to a real window, input methods for other scripts, Narrator, 150%.

## Agent timelines

- The Tasks window shows when each task ran and when it waited for you, as one bar and in words. A line below sums up everything that ended since Island started. The card has the same button.
- Known only from the status Island already receives: states and times. Kept in memory, cleared on exit, and absent on mirrored and unconfirmed displays. How many tokens or how much money a session used is not known, because Island never reads what a session says.
- Tests: working and waiting time, repeated states, a clock set back, the limit of 500 changes, totals after a row is dismissed, the button in the Tasks window and on the card, and nothing left after details are withdrawn. Pictures were reviewed in dark and light at 560 and 360.
- Not run: a timeline from a real Claude Code session.

## Desktop widget

- The Home page on the desktop of each display. Setting: `desktopWidget`.
- Tests: the place in every corner at 100% and 150% with a negative work area, displays without room, one widget for each display with its own privacy, lock, Hide all, a removed display, no measuring and no clock while covered, and its place right above the real desktop and below other windows. Pictures were reviewed in black, dark and light.
- In the running app both displays, at 125% and 100%, had theirs in the chosen corner. Once settled, Island used less than 1% of one core with both on, and 121 MB.
- Not run: "Show desktop" (Windows key and D), a click on the wallpaper with other windows open, desktop icons under the widget, 150% on hardware.

## Own websites

- Up to six buttons on Home, in a window apart from the music. Settings: `sites`, in a new section "Websites", which now also holds **Clear now**.
- Tests use a made-up browser: accepted and refused addresses, look-alike letters, only displays with details, a removed site ends, the window leaves when a display starts mirroring, and the settings. Pictures were reviewed at 460 and 280 DIPs.
- Not run: signing in to a site, a site next to playing music, 150%, Narrator.

## Shelf selection and feel

- Several files leave the shelf together. Settings has choices for the corners and for how quickly a card opens. They write the existing keys `cornerRadiusDip`, `hoverOpenMs` and `hoverCloseMs`, and leave values written by hand alone until someone chooses.
- Tests cover the selection with made-up files and a made-up drop, and the choices. Not run: dragging several real files into Explorer with the mouse.

## Notes

- A page with a to-do list and a note. Settings: `notes`.
- Tests: order, limits and cleaning of texts, the file at its largest, damaged files refused and set aside, nothing private in the file or on a counts-only display, saving while typing and on closing, eight tabs on the widest and narrowest card. Pictures were reviewed at 460 and 280 DIPs.
- Not run: see "Writing on the card".

## Weather

- Home shows the weather for a city from Settings (`weather`). The world clocks that came with it were removed on 31 December.
- Tests use a made-up service: what the questions contain and that they have no headers, one question for both displays, none while nobody looks, half an hour between questions and five minutes after a failure, old weather dropped after three hours, broken and impossible answers, no city name without details, a row that keeps its height. Clocks: every offered city against this PC's zones, summer time, day changes, half-hour zones. Settings: search, choosing, removing and the limit of four. Pictures were reviewed at 460 and 280 DIPs and in Settings at two widths.
- The real service answered Island's own code for London: six places, then a report with four days.
- Not run: the row in the running app over a whole day, a PC set to Fahrenheit, Narrator.

## Light on the PC

Measured on the development PC with the Release build, every feature the user has switched on, and one island.

- At rest: 16 ms of processor time in 50 s. About 100 MB private memory, 5 MB of it objects of Island. The guard of the taskbar adds 6 MB and no processor time.
- Start: two settings of .NET for long, heavy work are off now (profiling of running code and a second thread for memory). Processor time of the first 50 s went from 6.5 s to 3.8 s. These are single runs, and music may have played in some of them, which adds about 0.1 s every 5 s.
- A trace of the start shows 1.4 s of work on the main thread, a third of it for the window of the island. Nothing in it is done twice.
- Music: the small wave beside the time is the only thing that runs for long, at about 25 ms of processor time a second. It has one colour instead of three, which took about half the drawing in a test, and a step of it asks for no new layout.
- The setup now holds code compiled in advance. It took about 0.5 s off the processor time of a start in one run.
- Not measured: two displays, battery use, the graphics card, the first start after installing, the ten-minute idle run of TEST_PLAN.md with this version.

## Lyrics

- The Music page shows the words from lrclib.net as they are sung. Settings: `lyrics`.
- Tests use a made-up service: what the request contains and that it has no headers, no request from a closed page or a counts-only display, following, pausing and seeking, songs without lyrics, failures and trying again, hostile and oversized text. Pictures were reviewed at 460 and 280 DIPs.
- The real service answered Island's own code with synced lines for one well-known song.
- Not run: following real music by ear, a whole song, videos whose titles do not match a song, Narrator.

## Recording in the app

- Tests with a recorder that writes three bytes: the sign and Stop on both displays, in the card at two widths and in the task strip, the digits without a new name every second, mirrored displays, and Windows' own record that the islands are left out while recording and only then. Pictures of every state were reviewed at 460, 280, 216 and 168 DIPs.
- Not run: recording a real display from the app, the shortcut and tray entry by hand, a file longer than a few seconds, lock and unplugging while recording, Narrator.

## Issue #2, part 1

- One rule now decides both the privacy level and its reason, so the card, Tasks window and Settings give the same explanation. The card shows the unread count once.
- Real app, laptop saved with names shown, second display unsaved: the second display gave the reason and no row actions, **Open Tasks on personal display** moved the window to the laptop and showed names only there, and Settings opened on the right display.
- Not run: the personal display disappearing between the offer and the click, Narrator, 200% text, high contrast. Displays that cannot be verified can still be saved for their layout.

## Issue #2, part 3

- Rows are grouped under Needs review, Running and Recent. An empty list on a trusted display offers a test event and integration setup. Settings shows setup steps, the last status and a connection test for each integration, and Codex as unavailable.
- Real app: empty list, restricted display, test event, first group and connection test all behaved as designed.
- The Tasks window filters by All screens or This screen, using only a source window Island verified itself. A task without one, or whose window is minimised or closed, is Unassigned and stays under All screens. Unread failures without a source say Review in original tool. Mark all read affects only the rows shown.
- Tests cover scroll and keyboard focus while rows change group, and the button losing focus after Mark read. In the real app the filter kept a task from the same display; a task from another display was only tested with made-up bounds.
- Settings has four sections: Displays, Alerts, Integrations and Appearance. Opening it for a display scrolls to that display's controls, checked in the real app and by a test.
- The hover card stays for now, so part 2 is on hold.
- Not run: a build reported through the settings example.

## Motion

- The island opens in 240 ms and closes in 180 ms. The window keeps one size; only its region and drawn shape change. Follows the Windows animation setting and `motion`.
- Frame timing without a recorder, 20 changes per run on each display (120 and 96 DPI, 60 Hz): median 17 ms between frames.
- Screen recordings on both displays: resizing the window showed the old picture in the wrong place for a frame, which is why it no longer resizes. In five of the last six recordings the shape never moved the wrong way, with one off-centre frame in two of them. In the sixth the island was missing from the picture partway through, probably covered by another window. An earlier laptop recording also had few frames and was not explained.
- The script now watches just below the resting island, so it times the first visible change. Before that it watched a spot the card reached partway through its motion, which gave a hover p95 of 158 ms.
- Alerts with motion, 8 events: all on the expected display, median 124 ms, slowest 159 ms. The script watches a point near the banner's edge, which the growing shape reaches later. The 100-event result above is from before motion.
- Not run: reduced motion switched in Windows by hand, hover by hand, 165 Hz.

## Tested adapters

| Adapter | Windows | Tool version | Tested events | Enabled |
|---|---|---|---|---|
| Claude Code | 11 Pro 10.0.26300 | 2.1.358, one-shot (`-p`) sessions | Real: start, tool use, stop, session end. Simulated only: waiting, subagent stop | Opt-in pilot |
| Codex | - | None | None | No |

## Public release 0.3.0

Checked on 1 January 2027 on one PC with Windows 11: the published setup installed without questions, Island ran for ten seconds with default settings, and the uninstaller closed it and removed the program, its Start menu entry and nothing else. Not checked: a clean PC, an upgrade from an older version, and the warnings Windows shows for a downloaded, unsigned file.

## Not run

- F07 with another user, session or remote PC. F08 with a real permission prompt, and F10 with a real coding tool. One session was meant to test tool denial, but the harmless command was allowed to run. F11 beyond the settings folder and wire format.
- Ctrl+C in the wrapper.

- H01-H16 as written. The scripted run covers parts of H01 (at 125% / 100%, not 150%) and of H15.
- F02 buffer-too-small and zero-DPI faults. F01 and F12 are only partly covered by unit tests.
- Lock, sleep, docking and rotation.
- The redesign in the running app, with a real high contrast theme, with Windows' own text scaling and at two scalings at once.

## Assumptions and limits

- Project names need a saved display set to show them. The compact island never shows one. It can show a song title on a display that allows details.
- If Windows rearranges or mirrors displays without moving the task window, details can stay until Island hears about the change.
- While any active output cannot be identified, every display shows counts only. Island retries the scan three times.
- A sender's window is found through its parent processes. If that process has several windows, such as Windows Terminal with two open, the source stays unknown and the usual fallback applies.
- The receiver does not start when Island runs as administrator.
- One cold start of `island report` with Island closed took 397 ms including process start. The 300 ms limit covers only the connection.
- In one-shot sessions Claude Code logs the background `Stop` hook as cancelled while it exits. The status still arrived each time, but this is a race and could occasionally be lost.
- With a background subagent, Claude Code ends the main turn and later starts another, so Island can report a response before the subagent's result is in. Whether the second turn was announced was not confirmed.
- Codex hook details came from a summary of its documentation and must be checked again before I-20.
- M1 lists H06 and H08, but they rely on M2 features. Run them together with the M2 checks.
- Text is revealed while the card opens, so its left edge is cut off for a few frames.
- `integrations.codex` is validated and stored but unused.
- The in-use sign can stay on after a power loss, because Windows keeps the old record until the app uses the device again.
- While a new shortcut is being recorded, one that belongs to another app goes to that app, so Island cannot name it. The help text says so.
- A same-model replacement on the same port cannot be told apart from the original display.
- Fullscreen detection is a heuristic. Exclusive-fullscreen games are untested.
