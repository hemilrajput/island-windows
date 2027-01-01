# Interaction and visual specification

## Design intent

A compact panel should be readable at a glance and quiet while nothing changes. It should never take focus away from a terminal, cover an entire strip of browser tabs with an invisible hit target, or animate continuously on an idle monitor.

## Choose the island style

Open **Settings → Appearance and startup → Island style**. Floating island keeps the current layout. Attached notch joins the edge of the work area. Choose **Top centre** and **Dark** for a black notch at the top. In either style, hover opens the card, and everything happens on it. **Open island** in the tray menu and its shortcut open the same card for the keyboard. The fixed task strip has no card, so there they open the Tasks window.

**Fixed task strip** is an optional alternative for focused work. It replaces the expanding surface on every enabled display. It has no hover timer, media, countdown, shelf, clipboard, device controls or sensor indicators. Those services keep their own opt-in settings. Switch back to an expanding style to use their pages.

| Strip area | Behaviour |
|---|---|
| Active | Count running jobs with current status. |
| Review | Count current waiting jobs plus unread failures. The same grouping rule drives the list. |
| Tasks | Keep the button still and show the independent unread total. A success may be unread without needing review. A click opens the shared window even at zero. |
| Incoming notice | Replace the first two cells briefly with neutral text. Keep the Tasks button and hit region in place. Hover only highlights the button. |

The strip starts at 168 × 36 DIPs with 6 DIP corners, 8 DIPs down and 160 DIPs inward from the right anchor. Explicit display positions take priority. Narrow cells shorten to symbols and numbers with full accessible names. Both expanded styles retain the interactions below.

## Surfaces

| Surface | Default size in DIPs | Behaviour |
|---|---|---|
| Compact island | 168 × 36 | Top centre with an 8 DIP gap. Shows the symbol of the tool at work with the number of tasks, a waiting indicator and an unread count. At rest it shows the time and network. It is 48 DIPs wider while something goes on: a task, something due, a timer, music, or the microphone and camera signs. |
| Transient banner | Up to 360 × 64 | The state as a symbol, the tool as a small one, the news in bold and one line more. Closes by itself after four seconds, or eight when a task waits. **Go to it** opens the window the task came from, when Island knows it. A notification of another app has the app's picture and name, and what it says. No focus change. |
| Expanded card | 580 wide, as tall as its page, up to 720 | The first page is the music and the second one what is going on with the overview. Time, Notes, Shelf, Clipboard and Controls have a page each. |
| Task window | 560 × 440 preferred, 480 × 308 protected | Centre within the work area. Wrap counters and filters on narrow screens. One session display number, one unread chip. Escape closes the focused board. Leaving the window keeps it open. |
| Settings | 880 × 660 preferred | Resizable conventional window, constrained to the chosen work area. |
| Tray menu | Native menu | Tasks, Settings, Identify displays, Hide all / Show islands, Refresh displays, Exit. |

Use [MULTI_MONITOR.md](MULTI_MONITOR.md) to convert lengths and clamp. The compact panel and banner share one host on that monitor. A temporary notice must not create another permanent topmost window.

## States and interactions

| Current state | Input | Result |
|---|---|---|
| Compact | Pointer rests over actual island for 220 ms | Expand on that monitor if allowed. Cancel on early departure. |
| Compact | Intentional primary click | Open immediately. A screen that hides names shows what happens without the project, and a mirrored one only counts. |
| Compact | New eligible alert | Present one banner on the routed display, then return to compact. |
| Expanded on A | Deliberate open on B | Collapse A, open B. A passing pointer must not move the card. |
| Expanded | Pointer leaves card and anchor for 350 ms | Collapse, unless the card has the keyboard. Then it stays until the text is left or another window is chosen. |
| Expanded | New event on this screen | Add a non-blocking inline indicator. Keep scroll position and selected row. Never open a second banner over the card. |
| Banner | Another alert arrives | Queue at most three fresh items globally. Summarise additional results with one unread count. Expire after five seconds of waiting. |
| Any overlay | Escape in a focused Island view | Close the active card or task window without closing other applications. |
| Any | Presentation mode or session lock | Close detailed content, hide islands, silence alerts and cancel delayed opens immediately. |
| Hidden | Explicit show or unlock | Re-evaluate privacy and topology. Present compact state without replaying old notifications. |

A task can be unread even if its short banner expired. Mark read only on a deliberate acknowledgement or opening that task in a trusted view. Do not mark all tasks read merely because the user hovered.

## Keyboard and focus

Change a shortcut in Settings by choosing it and pressing the new keys. Escape or moving away cancels. Island checks the new shortcut first, so a refusal keeps the old one working. Each can also be turned off. Register without key repeat. If another application owns a shortcut, leave it untouched, say so in Settings with a **Change shortcut** button, and try again whenever settings change. A keyboard hook is unnecessary.

| Default binding | Action |
|---|---|
| `Ctrl+Alt+I` | Open the card on the last eligible foreground screen with the keyboard on it, using the foreground-first fallback order. Again closes it. Without room for a card, the Tasks window opens. |
| `Ctrl+Alt+Shift+I` | Toggle presentation hide for all islands. |
| `Tab` / `Shift+Tab` | Move through the focused card or task window in reading order. |
| `Enter` / `Space` | Activate the selected control. |
| `Escape` | Dismiss a focused Island view. Never intercept Escape typed in a different app. |

Set passive overlays to `ShowActivated=false`, `ShowInTaskbar=false` and prevent mouse activation at the native boundary. An island takes the keyboard in two cases only: someone clicks into a text on the card, or opens the card with the shortcut or the tray. The window can be activated for just that time. Every other click leaves the keyboard where it is.

- The card stays open while it has the keyboard, wherever the pointer is.
- Escape, saving a reminder or a click outside the text gives the keyboard back to the window that had it, if that window is still there and the user has not gone to another one.
- Clicking another window ends it too, and that window keeps the keyboard. Session lock, Hide all and mirroring end it at once.
- What was typed is never lost: the note is saved, and a line or reminder that was not added yet waits in memory for the next time.
- If Windows refuses to hand over the keyboard, the island stays passive.

For transparent corners or animated regions, limit the actual window region to the visible shape. Validate pointer behaviour over other processes with real apps. Do not assume transparent pixels or `WS_EX_TRANSPARENT` alone guarantee click-through.

## Content examples

| Event | Shows project names | Hides project names, or not saved yet | Mirrored or not confirmed |
|---|---|---|---|
| Running | “Web · Building” | “Build · Building” | “1 task active” |
| Waiting | “Claude Code · Needs your answer” | the same | “Task needs attention” |
| Failed | “Web · Tests failed” | “Tests · Tests failed” | “Task needs attention” |
| Turn complete | “Claude Code · Done” | the same | “Task updated” |
| Offline | “Reporter disconnected” | “Reporter disconnected” | “Status unavailable” |

A coding tool goes by its own name, because Island never learns what its sessions are about. On the card and in a notice a symbol stands for that name, and assistive technology and the tooltip say it. Project aliases are user-configured and still treated as private. No logs, prompts, commands, URLs or absolute paths on a banner. With presentation hide active, show nothing.

## Pages of the card

- **Symbols instead of names.** Tabs, tools, players and dials are symbols. The name is in the tooltip and is what assistive technology says. Words stay where they are the content: a song, a project, a state. An attached notch underlines the current tab. The microphone when available and Settings stay together on the right. A tab appears only for a page with content, and a single page has no tabs.
- **Music first.** The song or the way to start one has the first page to itself. The second page has what is going on, if anything, and the overview. A card never opens empty: with nothing at all to show it says “Nothing is going on”.
- **Names.** A lock on the right means that this display hides project names. One click shows them there, and saves the display if it was not saved. It is missing where the user cannot decide that: on a mirrored display and one that Island cannot tell apart. A click on it then opens Settings.
- **Hover is enough.** Resting on a symbol for an eighth of a second opens its page, and a click opens it at once. The symbol that lies under the pointer when the card opens does not count until the pointer comes back to it. While a website is open, or while something is being typed, only a click changes the page.
- Claude Code is connected in Settings. The card shows its sessions and nothing before that.
- The card opens on the music, or on the overview without any. A waiting task opens the overview, where it stands on top. Otherwise a due timer or reminder opens Time. Files held over the island open Shelf. When what is behind the open page goes away, the card returns to the first page.
- The small island says one thing at a time. A waiting task comes first, then something due, and both stay until someone answers. Running tasks, a running timer, the song and the time otherwise take turns: eight seconds each, and four for the time. Something new is shown at once. The next one rises into place in a quarter of a second, or simply appears when Windows or `motion` turns animation off. The width and the spoken name cover all of them, so neither changes with the turns. In Settings the turns can be switched off, which leaves only the most important. With nothing going on it shows the time, the network and, where a song may not be named, a small sound wave. Each part is shown whole or left out, and the time stays longest.
- The card is wide and low, so it covers little of the window below it.
- The page decides the height. An open card may grow, and never shrinks away from the pointer until it closes, changes page or loses permission to show details.
- An alert appears below the page, so nothing moves under the pointer.

## Home

On by default, because it holds nothing personal of its own. It can be switched off in Settings.

- **The day.** A clock face with the time, the date and what comes next in the middle. Its ring shows the day where the hand of a clock would point: the last four hours fade away behind the hand, and the next seven and a half lie ahead. When Claude Code or a build worked is solid, when it waited or failed has its own colour on top, and calendar events and reminders are hollow because they did not happen yet. The pointer on a part puts its name and time in the middle. While something works, a soft pulse leaves the hand.
- **The timer on the ring.** Press the ring and pull around it: a full turn is an hour, and letting go starts the timer. Back to the top or into the middle gives up. A click opens Time. The button in the lower corner starts 25 minutes and then pauses and resumes. While the timer runs, the middle counts down and a thin line inside the ring empties.
- **Corners of the day.** Like a watch: the shelf with a dashed edge, the battery as a small ring, the timer and the network. A PC without a battery leaves it out. The network's name is never read. The shelf button shows how many items there are and opens it. Files can be dropped anywhere on the island.
- **Levels.** Four tiles, wide and low on the usual card and square on a narrow one, that fill like a glass: processor, memory, graphics, and temperature on a PC that lets apps read it. Other PCs show how full the system drive is. They are measured every two seconds, and only while the overview can be seen, on the card or the desktop. A symbol says what each one measures. The surface swings when a level changes and settles within about three seconds. A number floats on a low level and lies under a high one, so the surface never runs through it.
- **Narrow.** Below 360 DIPs the day takes the whole width and the four levels stand in a row under it.
- **Weather.** Only after the user picks a city in Settings. One row with the sky, the temperature, today's range and, at 420 DIPs or wider, the next three days. The row keeps its height while it loads or when the service does not answer. Every display shows it, but only one with details names the city. Degrees follow the Windows region. The sky is drawn by Island, because the icon font of Windows has a sun, a moon and one cloud.
- **Websites.** Up to six buttons, each with the first letter of its address. The tooltip has the whole address. A site opens in a window under the island, apart from the music, and closes like the player: 15 quiet minutes later it ends. Only on displays with details.
- **On the desktop.** Off until a corner is chosen in Settings. The same page and a button for tasks, 400 DIPs wide and 24 from the edges, on the wallpaper of every display with an island and behind all other windows. It has no drop zone, because files dropped there belong to the desktop. Its buttons open the island's card. While one window covers it, it measures nothing and its clock rests. Session lock, Hide all, a removed display and the privacy of each display apply as they do to the island. Screenshots and recordings by Island leave it out.

### Game strip

- Off until a corner is chosen in Settings. One line with processor, graphics, memory, temperature where Windows offers it, and network speed, 12 DIPs from that corner of a display that a full-screen app covers. It also shows over videos and slide shows, because Island cannot tell a game from them.
- `Ctrl+Alt+Shift+G` hides it everywhere and shows it again. That choice lasts until Island ends or another corner is chosen.
- Clicks go through it and it never takes the keyboard. Every number has a fixed width, so nothing moves. The background is black at 84% in every theme.
- It measures every two seconds, and only while it is shown. Session lock, Hide all and a pending display change take it away, and a mirrored display never has one.
- It is an ordinary window. Island loads nothing into a game, so exclusive full screen hides it and there is no frame rate. Windows gives frame rates only to administrators or a special group.
- A display that hides names counts reminders instead of naming them. The desktop widget adds a line that says so.
- Frames per second are left out, because reading them from other programs needs administrator rights.

## Expanded task list

1. The overview lists only tasks that need someone: a live request, or a failure nobody has read. Running and finished ones are in the Tasks window. Without the overview, the card lists every task. It shows three rows. **Show more** opens the rest in place. The Tasks window has chips with how many wait, run and are unread.
2. Rows that need review (live requests and unread failures) come first, then running, then recent ones. The Tasks window has headings for them. A task that went quiet is recent, because its real state is unknown. Keep keyboard focus on the same task when new items arrive.
3. Each row displays the state as a symbol, the tool as a small one, an approved project alias, what happens and relative time. Optional progress requires measured progress from a producer.
4. The Tasks window can show only tasks from its own display, decided by the verified source window. Others are **Unassigned** and never dropped. Offer **Open source** only for an internally verified live window. Otherwise say “Review in original tool”. **Mark read** and **Dismiss** only update the local inbox.
5. A row says how long its task took and how much of that it waited for the user. A button opens the timeline of a row: a bar, where waiting is lower and has another colour, and the last 12 steps in words. Below the list, one line sums up what ended since Island started. All of it comes from states and times, never from what a session says.
6. Empty state reads “No tasks yet”. Provide a “Send test event” action for the synthetic demo and a link to integration settings.

## Notifications of other apps

Off until turned on in Settings. Each new notification that Windows receives comes up once, as a banner of four and a half seconds: the app's picture and name, then what it says. **Go to it** opens the app. With the card open it is one line at the bottom.

- **In the app’s colours.** Up to four strong colours of the app’s picture make a glow, rings that spread from the picture once, and a ring around it that runs down with the time left. A small speech bubble has three dots that move for a moment. Without animation the ring stays whole and nothing spreads. High contrast shows only the picture and the words, and a display that says only “New notification” keeps the plain bell, because colours would tell the app.
- **Who and what.** Displays that show names show the text. Other displays of the user show the app's name and “New notification”. Mirrored displays, and displays that Island cannot tell apart, say only “New notification”.
- **Without text.** For chosen apps the island says only “New message”, on every display. Slack is on this list from the start, in its app and in a browser that names the website.
- Task alerts go first. At most three wait, for up to 30 seconds. Island adds no sound, because Windows plays the app's own.
- Windows keeps showing its own notifications. Those can be turned off for each app in Windows Settings under **Notifications**, by clearing only **Show notification banners**. The island then still shows them.

## Now playing

Off until turned on in Settings. The first page of the card is a player: the artwork, title, artist and a small sound wave, with previous, play/pause and next beside them. Below, in one line, are the time played, the song, the time left and the volume of the PC while quick controls are on. The part that was played is a wave while it plays and straight while it rests, and it only grows, so it costs no animation. A narrower card puts the buttons below the title, the times and the volume below the song, and leaves out the sound wave. The small island can reuse the artwork as a thumbnail. The sound wave follows how loud the sound is. It rests while paused, while hidden and when Windows or `motion` turns animation off. The small island has a small wave that moves in the same way. The open music page takes soft colours from the cover on every surface, also on the black notch, darkened or lightened until the text on it stays readable. A cover without real colour, no cover and high contrast give the plain card. The small island shows the title while a song plays and no task is active or waiting. Tasks always win that space.

On a display that hides names, the player says **Media playing** with the three buttons. It has no title, artist, artwork, time or colours from the cover, and the small island does not change. **Show songs** next to that turns on titles, artwork and lyrics for every display that hides names, and Settings turns it off again. Project names stay hidden. Mirrored displays, and displays that Island cannot tell apart, never name a song that way. The player goes away when the music app closes. If the players below are on, **Play music** takes its place.

### Lyrics

Off until turned on in Settings, and only on displays that may name the song.

- Three lines under the song: the one before, the one being sung and the one after. The part keeps its height, so nothing below it moves. The current line wraps once, then ends in "…".
- "♪" stands for a pause, and for the time before the first line.
- Without lyrics for a song, or without a position to follow, nothing appears. There is no message, because the user did not ask for anything.
- Lines change exactly when they are due. Nothing runs while the page is closed or the song is paused.

### Players

Off until turned on in Settings. The card then has one round symbol each for YouTube Music and Spotify, beside the song or in its place when nothing plays.

- A button turns the card into the player's own website: the card grows to the width the site needs, the tabs stay on top, and any tab leads back. It takes the keyboard only with a click into the website, or when the button was chosen with the keyboard. It never opens by itself.
- The card stays open while the pointer is on the website or the website has the keyboard. Then it closes like any other card.
- The top bar has Back, both players, Reload and Close. Away from the player's own pages, such as when signing in, it shows the address of the site.
- Closing the card, or leaving for another tab, hides the website and the music goes on. The card, the small island and the keyboard's media keys control it. Escape closes the card only from the top bar, because the websites use that key themselves.
- One player at a time: the other one replaces it, so two never sound at once. A hidden player that stays silent for 15 minutes is unloaded.
- Session lock, Hide all, a display change and mirroring hide the website. The music goes on.
- The task strip has no card. There the website opens in a window next to it.
- Mirrored displays do not offer the players, because the pages show an account.
- Links to other sites open in the user's browser.

## Microphone and camera

Both parts are off until turned on in Settings.

**Mute.** One press of the shortcut or the button mutes every connected microphone in Windows. In the floating and attached styles the muted sign sits on each small island and unmutes with one click. It appears only when Windows confirms that every connected microphone is muted, because a false sign is worse than none. A microphone connected while muted from Island is muted too. Unmuting one in Windows ends that. Turning the control off or exiting never unmutes anyone.

**In use.** A microphone or camera symbol appears while an app uses one. The card says which app only on a display that allows details. While muted, the muted sign replaces the microphone symbol.

## Quick controls

Off until turned on in Settings, which adds the Controls page. It shows nothing personal, so it is the same on every display. Wi-Fi and Bluetooth switch with a click, and the arrow on them opens the list of Windows. **More** opens its quick settings.

- A wide card has volume and brightness next to each other, the power modes in one row, and up to four tiles in a row.
- **Volume** of the device Windows plays through, with a button that turns the sound off. Moving the slider turns it on again, as in Windows.
- **Brightness** of the display the card is on.
- **Power mode.** Efficiency, Balanced and Performance next to each other, as in Windows Settings under Power & battery. The one in use is filled and bold. Windows keeps one for the battery and one for the charger: the row says which of the two is in use, and a click changes only that one. It also says when energy saver is on. A PC without power modes does not have the row.
- **Wi-Fi, Bluetooth and power plan.** The label always says the state, so colour is never the only sign. The power button moves to the next plan that already exists, and is there only with more than one.
- **Sound output, night light and focus** open their page in Windows Settings, because Windows has no documented way for an app to change them.

Island connects to these when the page opens and lets go when it closes. A control this PC or display does not support is left out. Changes made elsewhere show at once, with one exception: a monitor cannot report its own buttons, so its level is read again each time the page opens.

## Time

Timer and reminders are one switch in Settings, the calendar another. Both are off until turned on.

- **Timer.** Start 5, 15, 25 or 45 minutes with one click, add 5, pause or stop. The digits run in the small island too, and redraw only while someone can see them.
- **Reminders.** The next ones, each with its day and repeat. A due one can be snoozed for 10 minutes or marked done. The plus opens a form in the same place: what, date, time and how often. It reads “tomorrow”, “Friday” or “2:30 pm” and says what it understood before saving. When others can see the display, the form closes and does not offer the words again there.
- **Calendar.** The next event with the time left, then what follows. A calendar that cannot be reached says so. Without one, **Add** opens its place in Settings.
- Timer, reminders and calendar are three blocks that look alike, each with its symbol, its name and one line that says how things stand.
- With counts only, the timer stays, reminders become a number and the calendar is left out.

## Notes

Off until turned on in Settings, and only on displays with details, because everything in it is private.

- **To do.** Open things first, in the order they were written. The circle marks one as done, which moves it below the others and strikes it through. **Clear done** removes those. The first four show, the rest on demand.
- The first row adds: type and press Enter, and it is ready for the next. The plus does the same.
- **Note.** One free text, written right where it stands and saved while typing. It grows to eight lines and then scrolls.
- With all eight pages on the narrowest card the microphone button leaves the header, so the other targets stay at least 24 DIPs wide. Its shortcut and the muted sign remain.

## Shelf

Off until turned on in Settings. Hold files over an island and the card opens on this page. Drop them to keep them at hand, then drag them out as a copy or a link, never as a move. A click selects a file, and **Select all** takes every one. Dragging a selected file takes the whole selection along, dragging another one takes only that. Closing Island empties the shelf. With counts only, the page gives the number of files and folders.

## Clipboard

Off until turned on in Settings. Text, links, pictures and files as cards in one row, newest first, with pinned items in front. A copied colour such as `#0078D4` shows as that colour. The wheel or the arrows move the row sideways. A click copies an item again and pastes nothing. Pin and remove appear under the pointer or with keyboard focus. With screenshots on, a button here starts one, and the card closes first so it is not in the picture. The page exists only on a display that allows details. Elsewhere it is taken out of the window, so assistive technology cannot find it either.

## Screenshots, colours and recordings

Off until turned on in Settings. Each has its own shortcut and a tile on the Controls page. Pressing the shortcut again closes what it opened, or ends the recording.

- Every display is covered by a still picture of itself, so nothing moves while choosing. This takes the keyboard, because the user just pressed a shortcut.
- **Screenshot.** Drag to mark an area. A click takes the whole display. The size shows beside the area.
- **Colour.** An enlarged view and the value follow the pointer. A click copies the value as `#RRGGBB`.
- **Keys.** Arrows move one pixel, with Shift 20. Enter sets the first corner, then finishes. Esc drops the area, then closes. A right click closes too.
- Switching to another app, locking and a display change close it without saving.
- The outcome shows as a normal banner on that display, without a file name.

**Recording.** One display at a time, without sound, for up to two hours. The shortcut and the tray menu take the display with the pointer, the tile its own display.

- Every island in every style shows a red square and how long it has run, and an open card shows a bar with **Stop** on every page. Any of them ends the recording, whichever display it is on. So do the shortcut, the tile and the tray menu.
- The islands stay on the screen and are left out of the file. So is a website on a card. The Tasks window is not, nor is a website next to the task strip.
- Windows draws its own yellow border around the display. Island leaves it on. It is the only sign while the islands are hidden.
- It ends by itself when its display goes away, changes size or starts or stops mirroring, at session lock, when the setting is turned off, when Island exits, after two hours and with less than 1 GB of free space. What was recorded is kept.

## Settings experience

One long page of rows, each with its text on the left and its control on the right, or below when there is no room. A list at the left jumps to a section and is hidden in a narrow window. Sections in this order: Displays, Alerts, Shortcuts, Integrations, Music, Websites, Microphone and camera, Capture, Home, Quick controls, Time, Weather, Notes, Files, Clipboard history, Appearance and startup. **Hide all islands**, **Exit** and any pending layout undo stay visible at the bottom.

- **Displays** shows the arrangement scaled from virtual desktop coordinates. Translate by the minimum X and Y for the diagram only. Preserve aspect ratio, primary indicator and negative offsets. Show each display’s resolution and scaling.
- **Identify displays** shows temporary numbered badges for three seconds. The numbers represent this session only. In presentation mode, use labels only inside settings.
- **Adjust this display** previews anchor, top gap, horizontal offset, compact width, privacy and fullscreen behaviour. Apply immediately with a 15-second undo for layout changes. Never preview private content on a protected screen.
- **Alerts** offers routing order, sounds, quiet hours as a future feature and a synthetic preview. Route previews obey all normal privacy rules.
- **Integrations** shows connection status, available events, setup steps, last event time, test action and disconnect. The test only checks that Island’s own receiver answers, and never counts as a status from a tool. No credential fields are needed for local status reporting.
- **Diagnostics** displays a redacted view and a manual refresh. **Reset layout** leaves privacy restrictions and integrations untouched.

## Visual tokens and motion

`Theme.cs` holds every colour and `Styles.xaml` every shared look. Nothing else sets a colour, except the music card's, which come from the cover.

| Element | Dark | Light |
|---|---|---|
| Surface / main text | `#1F2B35` / `#F5F8FB` | `#F1F5F9` / `#121A22` |
| Raised block | `#2A3843` | `#FFFFFF` |
| Secondary text | `#BDC8D3` | `#465463` |
| Accent: activity, switches, main button | `#66CBF6` | `#0A64A4` |
| All is well | `#6FD98A` | `#17692F` |
| Sound and song progress | `#45D6E6`, `#6F9BFA`, `#BE82FA` | `#0B8296`, `#2F62D9`, `#8A3FD1` |
| Waiting / failure | `#FFC978` / `#FFAFA5` | `#8A5A00` / `#B3261E` |

**Position.** On the top edge at the left, centre or right, or halfway down the left or right side. On a side the card opens inward and downward from the small island. It starts higher only when its tallest page would not fit, so changing pages never moves the header.

**In the taskbar.** The small island and its banners use the free part of the Windows taskbar, so nothing covers the tabs of a browser. The card opens upward above it, with its symbols at the bottom, where they stay while pages differ in height.

**Own taskbar.** One bar in Island's colours: Start, search and the apps in a block in the middle, and hidden icons, network, battery, time and date in a block at the right. Apps have the order of Windows. A dot stands for each open window, up to three, and a line with a soft light for the one in front, in the colour of the app's own symbol. Resting on an app shows its windows as live pictures, and each can be chosen or closed. A click starts an app, brings its only window to the front or puts it away, and with several windows opens the pictures. The middle button starts another one, and the right button has actions. The block with the network and the battery opens the Controls page of the card, and closes it again. Where that page is off, it opens quick settings of Windows. The island sits at the right, beside the block with the time, and its banners and card open from there. It leaves the time and the network to that block: with nothing to report it is only a small bell. There it looks like the other blocks and is only as wide as its content. Tasks that run or wait, and unread updates, each have a sign and a number on a tint of their own. Apps become narrower before they touch the island. On a display that hides names, pictures and titles are left out. The bar is for the pointer. The keys of Windows, such as Win+T and Win+1, still work on the original below it.

**Shape.** Floating is the default. Attached touches its edge of the screen, with square corners there and round ones elsewhere. Corner roundness goes from 0 to 18 DIPs.

**Surface.** Solid is the default. Black is `#000000` with neutral blocks and light text in either theme, so an attached island looks like a part of the screen's frame. A line of white at 8% surrounds it only while it is open. Only the open Music page has the colours of the cover instead. Frosted takes the wallpaper behind the island, removes all detail and dims it until every text colour keeps 4.5:1. The colours belong to the screen, so they stay in place while the island opens. Blocks and controls become see-through. Island reads the wallpaper once and again only when it or the displays change. It never captures the screen, so other windows do not show through. This is a drawn picture, so it also works with Windows' transparency effects switched off.

High contrast uses only the colours chosen in Windows. Text keeps at least 4.5:1 and symbols at least 3:1. Every state has its own symbol and word as well.

| Element | Value |
|---|---|
| Typography | Segoe UI Variable or Segoe UI. Body 14 DIPs, metadata 12 DIPs, headings 16 DIPs. |
| Spacing | 4 DIP base, 16 DIP card margin, 8 DIPs between blocks, 32 DIP targets. Tabs and header buttons are 30 to 34 DIPs. |
| Motion | Expand 420 ms, everything else 350 ms, on a spring that goes about 1.5% too far and settles. It is cut off at the window, so it shows mostly downward. The window keeps one size with room for every view. Only the drawn shape and the clickable region change. Turn back from the current shape when interrupted. Private rows disappear at once, not at the end. Stop animations at rest. Only two may go on, and only while the card is open and something works: a light along the edge of that row and the pulse at the hand of the day. A soft light follows the pointer over the edges of the blocks. Respect Windows animation preferences and `motion`: without animation all of these stand still or are left out. |
| Corners | Half the height for compact state, 18 DIPs for expanded state, 12 for blocks and 8 for controls. |

Support dark, light and Windows high contrast. Provide UI Automation names, keyboard focus indicators, text alternatives for colour and icons, and a single announcement for each alert. Test large text, right-to-left labels, long project aliases and mixed 60/165 Hz displays. No required background blur, acrylic or desktop capture.
