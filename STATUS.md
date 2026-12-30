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
| I-09 onwards | Not started. The CLI only prints a notice. |

## Evidence

- Debug and Release builds: no warnings or errors.
- `Island.Core.Tests`: 43 passed, including G01-G12. `Island.Windows.Tests`: 10 passed. None skipped.
- Real executable, scripted run: both islands at the exact expected rectangles, PerMonitorV2 active, foreground window unchanged, second launch exited and opened Settings, close request exited with code 0.

## Not run

- H01-H16 as written. The scripted run covers parts of H01 (at 125% / 100%, not 150%) and of H15.
- F02 buffer-too-small and zero-DPI faults. F01 and F12 are only partly covered by unit tests.
- Lock, sleep, docking, rotation, Duplicate mode and performance measurements.

## Assumptions and limits

- Every display shows counts only until saved profiles arrive in I-09.
- M1 lists H06 and H08, but profile restoration (I-09) and full protection (I-11) are M2 work. Finish those cases in M2.
- Fullscreen suppression is not implemented yet (I-11), so islands stay above fullscreen windows. Use Hide all.
- Presentation hide is not yet remembered across restarts.
