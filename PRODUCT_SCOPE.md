# Product scope and release decisions

## What we are building

A Windows utility that keeps short updates visible on the screens where work takes place. It should feel at home on a laptop alone, on two extended monitors and on mixed-resolution workstations. It should be possible to leave it running during a call, a screen share and a full day of coding.

A compact island is useful when it saves a window switch. A longer task like reviewing code, reading a log or approving a database change still belongs in its own application.

## People and workflows

| User | Current friction | Expected result |
|---|---|---|
| Developer using a laptop and monitor | Checks multiple terminals to see whether tests finished | The originating monitor signals failure once. Details are available from either screen. |
| Developer running two coding agents | One agent pauses while another is still working | The panel identifies the waiting project without showing prompts or code. |
| Presenter | A second display is visible to clients | A protected display shows no project name or event text. A global hide command removes every island. |
| Laptop user moving between desks | Windows changes screen positions and resolutions | Settings follow a reliably recognised display through docking and undocking. |
| Gamer or video editor | An overlay covers fullscreen content | The app suppresses only the occupied display, unless all displays are hidden by policy. |

## What ships when

| ID | Capability | Prototype M1 | First release V1 | Later |
|---|---|---|---|---|
| D01 | One island per enabled logical screen | Yes | Yes | Expand hardware coverage |
| D02 | Negative coordinates, mixed DPI and hot-plug | Yes | Yes | Additional driver and dock combinations |
| D03 | Per-display placement, visibility and preferences | Basic centring | Complete | Optional saved desk layouts |
| D04 | Tray controls, safe exit and restart | Yes | Yes | Portable preference export |
| U01 | Hover, click, keyboard and reduced motion | Hover and click | Complete | Themes and advanced effects |
| U02 | Per-display fullscreen and presentation privacy | Simulated | Complete | User-managed app rules |
| E01 | Shared tasks, one alert recipient and deduplication | Fake producer | Complete | Additional event types |
| E02 | Local build and test notifications | No | CLI and sample integrations | CI provider adapters |
| E03 | Coding assistant status | No | Codex and Claude Code where verified | Antigravity and other documented adapters |
| E04 | A shortcut to the originating window | No | If a live window is verified | Extra editor adapters |
| S01 | Preferences, local logs, privacy and access checks | Safe defaults | Complete | Optional encrypted history only if justified |
| S02 | Packaging and startup preference | Development build | Installation, removal and opt-in startup | Store distribution after validation |

M1 is a technical demonstration. V1 should be useful for real daily work. An agent integration without a supported, tested event source remains visibly unavailable. A normal build notification must still work without an AI tool installed.

## High-priority acceptance criteria

- **D01-D02.** In Extend mode, two enabled displays produce two independently placed islands. In Duplicate mode, one shared Windows surface produces one island. Display indices can change without swapping settings.
- **D03.** The developer can identify a screen, change its anchor and size, disable that screen, then restore it from the tray. Other screens retain their settings.
- **U01.** A passive alert never captures focus. A keyboard user can open the task list, navigate actions, dismiss it and return to work.
- **U02.** A protected display cannot show a project alias, application title, task contents or an actionable notification. Privacy takes precedence over user routing preferences.
- **E01.** One event creates one task update. There is at most one banner and one optional sound across the entire workstation. There may be no banner when all screens are suppressed.
- **E02.** A failed test is distinguishable from a successful one. The reporter never changes a build’s exit code.
- **E03.** A completed agent turn cannot silently become a successful build. A request for permission points the user back to the original tool.
- **S01.** The app works offline and under a standard Windows account. It is usable with no agent or CLI connected.
- **S02.** Removing the app restores any opt-in integration changes it owns, with a preview if a config has diverged. No unrelated user setting is removed.

## Later feature candidates

| Group | Potential additions | Dependency or reason to defer |
|---|---|---|
| Daily controls | Now playing, volume, battery, microphone mute, focus timer | Start with read-only media state. Verify the exact target device before mute or volume writes. |
| Engineering | GitHub Actions, Docker state, local services, VPS health, local AI model progress | Prefer status-only adapters. A local machine’s Docker control socket or an SSH key grants much more authority than a health check requires. |
| Personal workspace | File shelf, snippets, optional clipboard history, reminders, widgets | Separate retention, clearing, screen-share and redaction decisions are needed. |
| Mobile | Encrypted file exchange, phone as remote | These are two separate products with distinct access, consent and revocation requirements. |
| Games and creators | GPU/FPS overlay, OBS, capture indicators, stream chat | Device support, capture privacy and fullscreen behaviour need separate testing. |
| Visual customisation | Themes, wallpapers, optional Skia renderer, taskbar experiments | Measure on integrated graphics and multiple monitors first. A shell replacement has a wider failure impact. |

The owner has since chosen feature parity with NotchPixel. [ROADMAP.md](ROADMAP.md) M6-M11 sets the order.

### Explicit exclusions for V1

These apply to M1-M5. Clipboard history, screen recording, phone access and a taskbar replacement are now planned for later milestones, each off by default and with its own privacy review.

No arbitrary commands from incoming messages, automatic agent approvals, phone server, clipboard capture, global keystroke collection, desktop recording, taskbar replacement, credential discovery, code injection or cloud analytics. No third-party proprietary assets or copied product branding.

## What would justify keeping the app?

During a five-day pilot, record the number of useful alerts, duplicates, incorrect display choices, interruptions and accidental hover openings. Keep the log manually without recording project names. Ask whether the user stayed in the current app more often and whether any screen felt less usable. A low memory figure alone does not demonstrate value.

## Assumptions to revisit after M1

- Windows 11 x64 is the first test platform. Windows 10, ARM64 and cross-platform support are separate compatibility decisions.
- Default behaviour is one visible island on each enabled extended screen. A primary-only mode and a selected-display mode are available in V1.
- The first release is a local desktop utility. Pricing, branding, release channel and any account service remain undecided.
- A single expanded panel is the default. Independent collapsed windows remain visible on the other eligible screens. Test this with two real projects before enabling simultaneous expanded cards.
