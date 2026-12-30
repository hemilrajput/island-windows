# Implementation roadmap

Work in dependency order. Each ticket produces a testable result. Tick a box only when its evidence is recorded in [STATUS.md](STATUS.md).

## M0 · Local foundation

- [x] **I-01 — Solution bootstrap.** Follow [SETUP.md](SETUP.md). Create all six projects and reference boundaries. Confirm an ordinary-user build and test discovery. Keep the template window until recovery exists.
- [x] **I-02 — Geometry first.** Add signed pixel rectangles, DIP lengths, anchors, per-window scale conversion, size clamping and NoRoom. Run G01-G12 and translation properties.
- [x] **I-03 — Fake display feed.** Model a laptop, a left display, a portrait screen, a clone group and a failing query. Replay snapshots in arbitrary order. Verify the diff is idempotent.

**Exit criterion.** Pure tests can calculate placements on a machine with no secondary screen. Placeholder tests have been removed.

## M1 · First real multi-monitor demonstration

- [ ] **I-04 — Lifetime.** Add the session lock, tray, Settings, Refresh and Exit. Keep a hidden top-level message recipient. Verify safe shutdown and a second launch.
- [ ] **I-05 — Display probe.** Read monitor bounds, work areas, primary flag, active paths and provisional identity. Resolve clone groups. Add diagnostic output with no raw device identifiers.
- [ ] **I-06 — One overlay per screen.** Create non-activating hidden HWNDs, resolve DPI on the intended display, place and show compact islands. Add synthetic active and waiting indicators.
- [ ] **I-07 — Reconciliation.** Coalesce display changes, drop stale scans, apply the diff and release departed windows. Handle display scale, primary changes, suspend and resume.
- [ ] **I-08 — Interaction proof.** Implement hover, explicit click and one expanded owner. Ensure outside clicks and normal typing reach the correct app.

**Exit criterion.** Demonstrate H01-H06, H08, H13 and the multi-instance part of H15 on Windows. Run F01, F02 and F12. Capture before/after window counts. A generic label on each monitor is sufficient at this stage.

## M2 · Personalisation and privacy

- [ ] **I-09 — Preferences.** Add versioned settings, profile matching, assignment, live preview, undo and validated backup recovery. Check negative offsets and ambiguous IDs.
- [ ] **I-10 — Display settings.** Render a scaled monitor arrangement, identify displays, choose all/primary/selected and per-display anchor, size and privacy.
- [ ] **I-11 — Protection.** Implement presentation hide, lock, per-display fullscreen detection, generic clone content, safe task-window behaviour and redacted diagnostics.
- [ ] **I-12 — Accessibility.** Provide keyboard entry, focus management, high contrast, reduced motion and a recovery action for unavailable hotkeys.

**Exit criterion.** H07 and H09-H15, F03-F04 and the UI portion of F11 pass on the documented desktop. Unknown displays never inherit personal details.

## M3 · Shared task inbox

- [x] **I-13 — Reducer.** Implement immutable task transitions, sequence handling, incomplete evidence, unread state, bounded history, stale detection and fake time.
- [x] **I-14 — Router.** Implement source-first, foreground-first and primary-only policies, with a single alert reservation and optional sound.
- [ ] **I-15 — Task UI.** Show active, waiting and recent items from a shared snapshot. Add a verified-window action, global mark-read and dismiss.
- [x] **I-16 — Stress.** Simulate simultaneous task completions, a removed target and multiple monitors while a banner is being shown.

**Exit criterion.** R01-R16 pass with deterministic fake adapters and at least one two-display demonstration. Repeated delivery produces no duplicated notices.

## M4 · Local developer workflows

- [ ] **I-17 — Status receiver.** Enforce [SECURITY.md](SECURITY.md), frame limits, local/session identity, deadlines, enablement flags and strict types.
- [x] **I-18 — CLI.** Implement report, help and dry-run. Provide optional PowerShell wrappers for Laravel tests and Next.js builds that preserve exit status.
- [x] **I-19 — Provider correlation.** Define the secondary adapter payload and fixture tests for overlapping turns, missing IDs and interrupted sessions. Keep all strings redacted.
- [ ] **I-20 — Codex pilot.** Verify the installed version with synthetic sessions and user-approved hooks. Start with read-only lifecycle state.
- [ ] **I-21 — Claude Code pilot.** Repeat start, waiting and completion tests, including subagents, tool denial and uninstall. Preserve existing hooks.
- [ ] **I-22 — Adapter controls.** Report unavailable versions clearly and allow disconnection without changing any unrelated hook.

**Exit criterion.** F05-F11 pass against the actual enabled sources. Each adapter has an OS, host, version and tested-event list. An unverified adapter remains disabled.

## M5 · Release candidate

- [ ] **I-23 — Performance.** Record the complete [measurement plan](TEST_PLAN.md) in Release mode. Profile any budget miss on integrated graphics before choosing visual effects.
- [ ] **I-24 — Packaging.** Decide the private pilot package and update route. Test clean install, previous-version upgrade, startup opt-in, rollback, uninstall and emergency recovery.
- [ ] **I-25 — Pilot.** Run a five-day normal-work trial with voluntary, sanitised feedback. Verify at least one three-display case, real or explicitly labelled virtual.
- [ ] **I-26 — Release review.** Complete the privacy checklist, document unsupported configurations and publish the compatibility matrix with known gaps. Do not distribute publicly until the release channel and signing have been reviewed.

## First coding session

Begin with I-01 and I-02. Build a pure placement policy and exercise the supplied JSON. If time permits, use I-03 to demonstrate that a topology change reuses the surviving display object. Keep the first pull request easy to review. Live AI providers, mobile control and taskbar replacement are outside that first change.

## Why the order matters

Adding providers before the window lifecycle is reliable can make each display look like an independent subscription. That creates duplicate alerts and multiplies background work. A fake event stream makes routing errors reproducible. Once the monitor logic is stable, the same tests can run against every new adapter.
