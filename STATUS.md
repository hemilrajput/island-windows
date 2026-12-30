# Implementation status

**30 December 2026.**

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
| I-17 onwards | Not started. The CLI only prints a notice. |

M1, M2 and I-15 tickets stay unticked in the roadmap until their hardware checks are recorded.

## Evidence

- Debug and Release builds: no warnings or errors.
- `Island.Core.Tests`: 120 passed, including G01-G12 and R01-R16. `Island.Windows.Tests`: 22 passed. None skipped.
- Real executable, scripted run: both islands at the exact expected rectangles, PerMonitorV2 active, foreground window unchanged, second launch exited and opened Settings, close request exited with code 0.
- Real executable, M2 scripted run with simulated input: a topmost borderless window on display 2 hid only that island, which returned afterwards. A borderless window behind a maximised one hid nothing. Presentation hide closed the task window and survived a restart. Island never became the foreground window at startup.
- A real shortcut conflict (Ctrl+Alt+Shift+I) was reported in Settings.
- Real executable, M3 scripted run with fabricated tasks: three alerts, each on one display only, without taking focus. Display 1 was allowed details and showed project names. The task window dropped them when moved to display 2, which allows counts only.
- That run exposed settings toggles that ignored assistive technology. Fixed, with a regression test.

## Not run

- H01-H16 as written. The scripted run covers parts of H01 (at 125% / 100%, not 150%) and of H15.
- F02 buffer-too-small and zero-DPI faults. F01 and F12 are only partly covered by unit tests.
- Lock, sleep, docking, rotation, Duplicate mode and performance measurements.

## Assumptions and limits

- Project names need a saved display set to show them. The compact island always stays neutral.
- A task window dragged onto a protected display is redacted once it arrives, so a brief glimpse is possible.
- Only the test alert has a source window. Real sources arrive with M4.
- M1 lists H06 and H08, but they rely on M2 features. Run them together with the M2 checks.
- Island has no animations yet, so the `motion` setting is stored but has nothing to change.
- `launchAtSignIn` and `integrations` are validated and stored but unused.
- Shortcuts can only be changed by editing settings.json while Island is closed.
- A same-model replacement on the same port cannot be told apart from the original display.
- Fullscreen detection is a heuristic. Exclusive-fullscreen games are untested.
