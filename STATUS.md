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
| I-13 onwards | Not started. The CLI only prints a notice. |

M2 tickets stay unticked in the roadmap until their hardware checks are recorded.

## Evidence

- Debug build: no warnings or errors. The Release build was last checked at M1.
- `Island.Core.Tests`: 90 passed, including G01-G12. `Island.Windows.Tests`: 18 passed. None skipped.
- Real executable, scripted run: both islands at the exact expected rectangles, PerMonitorV2 active, foreground window unchanged, second launch exited and opened Settings, close request exited with code 0.
- Real executable, M2 scripted run with simulated input: a topmost borderless window on display 2 hid only that island, which returned afterwards. A borderless window behind a maximised one hid nothing. Presentation hide closed the task window and survived a restart. Island never became the foreground window at startup.
- A real shortcut conflict (Ctrl+Alt+Shift+I) was reported in Settings.

## Not run

- H01-H16 as written. The scripted run covers parts of H01 (at 125% / 100%, not 150%) and of H15.
- F02 buffer-too-small and zero-DPI faults. F01 and F12 are only partly covered by unit tests.
- Lock, sleep, docking, rotation, Duplicate mode and performance measurements.

## Assumptions and limits

- Every display shows counts only until project names arrive with M3, whatever its privacy setting.
- M1 lists H06 and H08, but they rely on M2 features. Run them together with the M2 checks.
- Island has no animations yet, so the `motion` setting is stored but has nothing to change.
- `soundEnabled`, `launchAtSignIn`, `routing` and `integrations` are validated and stored but unused.
- Shortcuts can only be changed by editing settings.json while Island is closed.
- A same-model replacement on the same port cannot be told apart from the original display.
- Fullscreen detection is a heuristic. Exclusive-fullscreen games are untested.
