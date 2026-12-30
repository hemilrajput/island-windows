# Engineering instructions for Island

This is a Windows desktop project for a multi-monitor developer island. Follow the user’s current request and the repository conventions below. Read [README.md](README.md), the current [roadmap](ROADMAP.md) milestone and the relevant design files before changing code.

## First implementation assignment

When asked to start coding from this documentation, initialise the solution in [SETUP.md](SETUP.md) if it does not already exist. Implement I-01 through I-03, then progress toward the M1 demonstration. Run portable tests where possible. Keep untested Windows-specific claims explicit.

Expected first review:

1. Six projects, correct references and a desktop manifest with PerMonitorV2.
2. An independent geometry policy with G01-G12 tests sourced from [TEST_PLAN.md](TEST_PLAN.md).
3. A deterministic display snapshot diff with add, remove, retain, clone and stale-generation tests.
4. A short status note describing the build environment, commands run, observed results and remaining hardware checks.

## Code conventions

- Use modern C# with nullable reference types enabled. Treat DIPs, physical pixels, display IDs, profile IDs and task IDs as distinct concepts.
- Keep Core platform-independent. Isolate native handles and P/Invoke in the Windows project. Use explicit struct layouts, correct pointer sizes, bounded marshalling and checked native results.
- Only the WPF dispatcher may create, update or close windows. Dispose timers, event subscriptions and native hooks when their owner is removed. Give asynchronous operations cancellation tokens and terminal handling.
- Prefer immutable snapshots, pure policy functions and injected clocks. Avoid hidden global state that makes routing tests dependent on the physical machine.
- Reuse the current project’s conventions. Keep changes focused on the requested milestone. Avoid adding frameworks or heavyweight dependencies without an identified need.
- Keep settings keys and protocol fields aligned with [SETTINGS.md](SETTINGS.md) and [INTEGRATIONS.md](INTEGRATIONS.md). Change the corresponding documentation and tests in the same change.

## Multi-monitor invariants

- One desktop process per interactive user session. One island per enabled logical display. Shared data and subscriptions across displays.
- Use the monitor work area including negative coordinates. Convert DIP lengths once. Never persist an HMONITOR or monitor number as identity.
- A passive alert cannot take focus. A single accepted event may show at most one banner and trigger at most one sound.
- Detaching a screen cannot lose tasks, keep an orphan window alive or reveal a protected project on the replacement display.
- An unknown display starts generic. A cloned group stays generic. Global hide and session lock suppress overlays and sounds.

## Boundaries

Test with fabricated tasks and dummy data. A normal build must not register agent hooks, enable sign-in startup, modify real project configuration or grant permissions. Keep real adapters opt-in. Do not approve tool actions or accept shell commands through the status protocol. Do not commit credentials, private logs or personal monitor fingerprints.

## Verification

Use the restore, build and test commands in [SETUP.md](SETUP.md). Add regression coverage for every observed geometry, lifecycle or routing bug. If the host lacks an interactive Windows desktop, continue platform-independent work and label Windows checks as unrun. Do not claim that unit tests prove DPI, docking, notification-area recovery or keyboard behaviour on hardware.

Before reporting completion, list the tickets addressed, changed modules, tests that ran, tests that did not run and any assumptions that remain. Do not mark unrelated tickets complete.
