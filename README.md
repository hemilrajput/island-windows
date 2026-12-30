# Island for Windows

<img src="assets/island.png" width="96" alt="Island's icon: a dark pill on the sea at dusk">

**Project brief 0.1 · 30 December 2026 · Implementation specification**

Island is a small panel on each Windows display. It shows which task needs attention while you work in another window. The first prototype should prove that panels stay on the correct screens when you change scaling, disconnect a monitor or switch between Extend and Duplicate.

This folder contains the project documentation, design decisions, test data and build instructions. Implementation progress is recorded in [STATUS.md](STATUS.md). [SETUP.md](SETUP.md) says how to build the setup file and install it. “Island” is a working name. The product design is independent of NotchPixel.

## The first experience

Imagine a laptop on the right at 150% scaling and a larger monitor on the left at 100%. You start a frontend build on the left, then move to a Laravel project on the right.

1. Each display has its own compact island. Both show a count of active tasks.
2. The build fails. The left island shows one short alert. The right island updates its badge quietly. You hear at most one sound, if enabled.
3. Open the right island to see the same task. Marking it read updates both displays.
4. Unplug the external display. The running tasks stay available on the laptop.
5. Plug it back in. Its size, position and privacy settings return if the display can be identified reliably.

The app should never move the keyboard focus simply because a build finished.

## Working decisions

| Area | Starting choice | Reason |
|---|---|---|
| Platform | Windows 11 x64, C# and .NET 10 LTS | One platform to test well for the first build |
| Desktop UI | WPF with a small Win32 interop layer | Fast iteration on layout, keyboard access and real window behaviour |
| Displays | One process per user session, one island per enabled logical display | Each screen gets independent DPI, placement and visibility |
| Content | One central task store, separate presentation state for each display | A single event cannot create duplicate tasks |
| Alerts | Prefer the source display, then the screen being used | Preserve context without interrupting every monitor |
| Data | Versioned local JSON for preferences, in-memory task history | No server, login, cloud sync or database needed for the first release |
| Integrations | Local status events, opt-in for each source | A build or agent can report status without gaining remote control |
| Product direction | Monitor support first, developer workflows next, desktop utilities later | Validate the main reason to use the product before adding optional features |

The technology choices, shortcuts, size limits and performance budgets are proposed defaults. They can change after the first measurements. Multi-monitor operation is the core requirement.

## Where to start

| File | Use it for |
|---|---|
| [PRODUCT_SCOPE.md](PRODUCT_SCOPE.md) | Decide what belongs in the prototype, first release and later versions. |
| [MULTI_MONITOR.md](MULTI_MONITOR.md) | Implement display discovery, mixed DPI, placement, reconnection and alert routing. |
| [ARCHITECTURE.md](ARCHITECTURE.md) | Set up projects, interfaces, data flow and application lifetime. |
| [UX_SPEC.md](UX_SPEC.md) | Build collapsed, expanded, alert, keyboard and privacy states. |
| [SETTINGS.md](SETTINGS.md) | Implement the preferences format, validation and recovery. |
| [INTEGRATIONS.md](INTEGRATIONS.md) | Connect local builds, Codex and Claude Code through a bounded status protocol. |
| [SECURITY.md](SECURITY.md) | Review permissions, sensitive data and failure cases. |
| [SETUP.md](SETUP.md) | Create the Windows solution, configure DPI awareness and run the first tests. |
| [ROADMAP.md](ROADMAP.md) | Work through ordered engineering tickets with clear exit criteria. |
| [TEST_PLAN.md](TEST_PLAN.md) | Run geometry fixtures, routing tests, hardware checks and performance measurements. |
| [AGENTS.md](AGENTS.md) | Give a coding assistant repository conventions and the first assignment. |
| [REFERENCES.md](REFERENCES.md) | Check Microsoft, OpenAI and Anthropic documentation for implementation details. |

## First pull request

Start with [SETUP.md](SETUP.md). Build the solution and pure geometry tests from [TEST_PLAN.md](TEST_PLAN.md). Then show a compact non-activating window on each detected display. Feed it synthetic tasks before installing any real integration.

The first demonstration is complete when both islands remain sharp, separately positioned and usable across a scale change, a primary swap and a disconnect. Record which tests were simulated and which were run on real hardware. Do not mark the Windows milestone complete from a mock screenshot.

## Decision ownership

- The display algorithm and routing order live in [MULTI_MONITOR.md](MULTI_MONITOR.md).
- [SETTINGS.md](SETTINGS.md) owns persisted keys and defaults. [INTEGRATIONS.md](INTEGRATIONS.md) owns the wire format.
- [TEST_PLAN.md](TEST_PLAN.md) owns expected results. Update the corresponding fixtures whenever behaviour changes.
- Start from the extracted directory so all relative links work. Keep these files together at the repository root until a new structure is agreed.
