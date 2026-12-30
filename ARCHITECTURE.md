# Application architecture

## Foundations

Use one non-elevated desktop process per interactive Windows user session. Keep task state independent of any window. A short-lived CLI can submit local status. The application continues to operate if all islands are temporarily hidden or a provider fails.

Start with WPF for both the overlay and settings. A custom Direct3D or Skia renderer can follow if measured CPU, memory or frame pacing justifies replacing the view layer. There is no browser runtime, Windows service, hosted API or SQL database in the first design.

```mermaid
flowchart TD
    OS[Windows events] --> REG[Display registry]
    REG --> CTRL[Window coordinator]
    CFG[Validated settings] --> CTRL
    CFG --> ROUTE[Alert router]
    CLI[Local reporters] --> PIPE[Status receiver]
    PIPE --> REDUCE[Task reducer]
    DEMO[Synthetic tasks] --> REDUCE
    REDUCE --> ROUTE
    REG --> ROUTE
    ROUTE --> CTRL
    CTRL --> V1[Laptop window]
    CTRL --> V2[External window]
    REDUCE --> INBOX[Shared task list]
    INBOX --> CTRL
```

## Project boundaries

| Project | Owns | References |
|---|---|---|
| `src/Island.Core` | Immutable models, geometry, policies, state reducer, protocol validation, settings validation | Base class library only |
| `src/Island.Windows` | Win32 display queries, identity, window placement, event hooks, secure pipe transport | Core |
| `src/Island.Desktop` | WPF application, tray, views, dispatcher, composition root, settings persistence | Core, Windows |
| `src/Island.Cli` | Bounded event publisher, typed flags and optional tool adapters | Core, Windows |
| `tests/Island.Core.Tests` | Deterministic tests using fake clocks, display snapshots and event streams | Core |
| `tests/Island.Windows.Tests` | Native interop, session security, real HWND and lifecycle integration tests | Core, Windows, Desktop |

Use `net10.0` for Core and its tests. Use `net10.0-windows` for Windows and Cli, and `net10.0-windows10.0.19041.0` for Desktop and its tests, which need the media and radio APIs. Configure x64 for Windows builds. Keep `System.Windows`, P/Invoke and HWNDs outside Core. Protocol models may be shared by reference through Core.

## Suggested interfaces

The types below are contracts for implementation. They omit constructors, concrete adapters and error implementations.

```csharp
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom);
public readonly record struct SurfaceId(Guid Value);
public readonly record struct ProfileId(Guid Value);
public sealed record Surface(
    SurfaceId Id, ProfileId? Profile, PixelRect Bounds, PixelRect Work,
    int Dpi, bool Primary, bool IsClone, bool IdentityConfirmed);
public sealed record Topology(long Generation, IReadOnlyList<Surface> Screens);
public sealed record Placement(PixelRect? Bounds, bool UseTaskWindow);
public interface IDisplayProbe
{
    ValueTask<Topology> ReadAsync(long generation, CancellationToken token);
}
public interface IPlacementPolicy
{
    Placement Calculate(Surface screen, PanelSpec panel);
}
public interface IAlertRouter
{
    RouteDecision Choose(TaskTransition transition, RoutingSnapshot snapshot);
}
public interface IIslandHost : IDisposable
{
    SurfaceId Id { get; }
    void Apply(Placement placement, IslandPresentation view);
    void Hide();
}
```

A null placement indicates no usable area. In the host, maintain a separate native binding for each runtime ID. A topology can carry a provisional DPI during discovery. An initial hidden HWND measurement must finalise the correct DPI before showing it. Native callbacks are allowed to queue an invalidation, never to mutate a WPF control directly.

## Runtime owners

| Owner | Responsibilities | Lifetime |
|---|---|---|
| App coordinator | Session mutex, tray, recovery actions, startup order and shutdown | One per desktop process |
| Display registry | Latest complete snapshot, profile associations and generation numbers | One |
| Window coordinator | Dictionary by surface ID, diff, expansion ownership and disposal | One |
| Island host | Window, view model, native bindings, hover token and active animation | One per enabled usable surface |
| Task reducer | Single writer for job sequences, terminal state, unread count and deduplication | One |
| Alert coordinator | Presentation reservations, expiration, queue policy and sound | One shared instance |
| Context tracker | Foreground display, pointer on demand and verified live source windows | One |
| Settings store | Validated immutable snapshot, migration and atomic persistence | One |
| Input adapters | Convert source-specific events to a narrow contract | One per enabled source, independent of display count |

## Application lifetime

1. Acquire a local, session-scoped single-instance lock for this user. A second launch signals the first process through a separate fixed “show settings” action or exits cleanly. Never create a second set of islands.
2. Initialise redacted local logging, settings and global visibility state. Configure WPF explicit shutdown. Create an invisible top-level event recipient, tray icon and recovery action. Recreate the tray icon on Explorer restart.
3. Register hotkeys and native events. Mark missing capabilities in settings without preventing the tray from opening. Perform initial discovery and reconcile the window dictionary.
4. Start a synthetic source in a development build only. Start the optional local receiver after all privacy and permission checks pass. Connect each provider once.
5. Stop accepting new input on exit. Cancel in-flight scans and timers, detach callbacks, close task and island windows, release native handles, unregister hotkeys, dispose the tray, finish a bounded settings flush and release the session lock. Explicitly shut down WPF.

If a critical initialisation step fails before a recovery path exists, show one actionable message and exit. Do not leave an invisible process behind.

## Concurrency and consistency

- Queue external input into a bounded channel. A single reader validates sequence and updates the task store. Publish immutable view snapshots to the UI. Keep Win32 callbacks brief, root delegates for their registered lifetime and release them on their owning thread.
- The dispatcher owns all HWND mutation and all routing reservations. It reads one versioned combination of screen eligibility and user settings per decision. Re-check the generation immediately before presenting.
- Prefer event callbacks to polling. Coalesce progress updates to at most four visual changes per second per active job. Completion and privacy changes bypass the progress delay.
- Never query monitor topology once per frame or once per agent. Avoid blocking waits on the UI thread. Cancel obsolete work, ignore stale completions and bound retries.
- Keep per-monitor state small. Adding a display should add a window and subscriptions to shared snapshots, without creating extra process watchers, sounds or task stores.

## State transitions and recovery

| Failure | Behaviour |
|---|---|
| Invalid configuration | Preserve the bad file, try a validated backup, otherwise use generic privacy defaults. |
| One display cannot create its HWND | Keep the other displays operational. Report the affected display anonymously in the tray. |
| DPI reports zero or bounds become invalid | Hide the affected window and schedule bounded reconciliation. |
| App running as administrator | Avoid connecting to a lower-trust pipe. Prefer relaunch as a standard user. |
| Provider stops or becomes outdated | Mark disconnected or stale. Never infer success from a missing process. |
| Hook or hotkey conflict | Leave the conflicting action unregistered. Show a binding error and keep a tray alternative. |
| Queue full | Return busy, coalesce replaceable progress and keep the task list responsive. |
| No enabled screens | Keep the tray usable. Open settings on a visible work area when requested. |

## Diagnostics

A local diagnostics page may display app version, generation, count of logical surfaces, work rectangles, actual per-window DPI, eligible flags, last routing reason and allocated window count. Generate a preview without private names before export. No automatic upload.

Use the normative rules in [MULTI_MONITOR.md](MULTI_MONITOR.md), the settings contract in [SETTINGS.md](SETTINGS.md) and test cases in [TEST_PLAN.md](TEST_PLAN.md).
