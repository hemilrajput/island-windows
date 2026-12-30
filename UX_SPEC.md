# Interaction and visual specification

## Design intent

A compact panel should be readable at a glance and quiet while nothing changes. It should never take focus away from a terminal, cover an entire strip of browser tabs with an invisible hit target, or animate continuously on an idle monitor.

## Surfaces

| Surface | Default size in DIPs | Behaviour |
|---|---|---|
| Compact island | 168 × 36 | Top centre with an 8 DIP gap. Shows activity count, waiting indicator and unread count. |
| Transient banner | Up to 320 × 64 | Short result and a status icon. Auto-closes after four seconds. No focus change. |
| Expanded card | 380 × 320 preferred, 380 × 176 with counts only | Filterable list of current and recent tasks with explicit actions. Scroll inside. With counts only it says why, opens Settings for that display and, if one is available, offers the tasks on a personal display (40 more DIPs). |
| Task window | 560 × 440 preferred | Normal focusable WPF window for keyboard access and small-screen fallback. |
| Settings | 820 × 620 preferred | Resizable conventional window, constrained to the chosen work area. |
| Tray menu | Native menu | Tasks, Settings, Identify displays, Hide all / Show islands, Refresh displays, Exit. |

Use [MULTI_MONITOR.md](MULTI_MONITOR.md) to convert lengths and clamp. The compact panel and banner share one host on that monitor. A temporary notice must not create another permanent topmost window.

## States and interactions

| Current state | Input | Result |
|---|---|---|
| Compact | Pointer rests over actual island for 220 ms | Expand on that monitor if allowed. Cancel on early departure. |
| Compact | Intentional primary click | Open immediately. On a generic screen, show only neutral counts. |
| Compact | New eligible alert | Present one banner on the routed display, then return to compact. |
| Expanded on A | Deliberate open on B | Collapse A, open B. A passing pointer must not move the card. |
| Expanded | Pointer leaves card and anchor for 350 ms | Collapse unless keyboard interaction or an owned popup is active. |
| Expanded | New event on this screen | Add a non-blocking inline indicator. Keep scroll position and selected row. Never open a second banner over the card. |
| Banner | Another alert arrives | Queue at most three fresh items globally. Summarise additional results with one unread count. Expire after five seconds of waiting. |
| Any overlay | Escape in a focused Island view | Close the active card or task window without closing other applications. |
| Any | Presentation mode or session lock | Close detailed content, hide islands, silence alerts and cancel delayed opens immediately. |
| Hidden | Explicit show or unlock | Re-evaluate privacy and topology. Present compact state without replaying old notifications. |

A task can be unread even if its short banner expired. Mark read only on a deliberate acknowledgement or opening that task in a trusted view. Do not mark all tasks read merely because the user hovered.

## Keyboard and focus

Proposed bindings are configurable. Attempt system registration once per process with no key repeat. If a binding is unavailable, leave the existing application’s binding untouched and show a change shortcut action. A keyboard hook is unnecessary.

| Default binding | Action |
|---|---|
| `Ctrl+Alt+I` | Open the accessible task window on the last eligible foreground screen, using the foreground-first fallback order. |
| `Ctrl+Alt+Shift+I` | Toggle presentation hide for all islands. |
| `Tab` / `Shift+Tab` | Move through the focused task window in reading order. |
| `Enter` / `Space` | Activate the selected control. |
| `Escape` | Dismiss a focused Island view. Never intercept Escape typed in a different app. |

Set passive overlays to `ShowActivated=false`, `ShowInTaskbar=false` and prevent mouse activation at the native boundary. Use a separate ordinary focusable window for deliberate keyboard entry. Do not try to type into a permanently non-activating HWND. If Windows denies foreground activation, expose an explicit taskbar or tray route. Restore prior focus only if the target is still valid and the user has not switched elsewhere.

For transparent corners or animated regions, limit the actual window region to the visible shape. Validate pointer behaviour over other processes with real apps. Do not assume transparent pixels or `WS_EX_TRANSPARENT` alone guarantee click-through.

## Content examples

| Event | Confirmed personal screen | Generic or mirrored screen |
|---|---|---|
| Running | “Web · Building” | “1 task active” |
| Waiting | “API · Review in Codex” | “Task needs attention” |
| Failed | “Web · Tests failed” | “Task needs attention” |
| Turn complete | “API · Response ready” | “Task updated” |
| Offline | “Reporter disconnected” | “Status unavailable” |

Project aliases are user-configured and still treated as private. No logs, prompts, commands, URLs or absolute paths on a banner. With presentation hide active, show nothing.

## Expanded task list

1. Header contains status summary, unread count and settings action.
2. Group rows under **Needs review** (live requests and unread failures), **Running** and **Recent**. A task that went quiet is recent, because its real state is unknown. Keep keyboard focus on the same task when new items arrive.
3. Each row displays the status icon, an approved project alias, activity label and relative time. Optional progress requires measured progress from a producer.
4. The Tasks window can show only tasks from its own display, decided by the verified source window. Others are **Unassigned** and never dropped. Offer **Open source** only for an internally verified live window. Otherwise say “Review in original tool”. **Mark read** and **Dismiss** only update the local inbox.
5. Empty state reads “No tasks yet”. Provide a “Send test event” action for the synthetic demo and a link to integration settings.

## Settings experience

Sections in this order: Displays, Alerts, Integrations, Appearance. **Hide all islands**, **Exit** and any pending layout undo stay visible at the bottom.

- **Displays** shows the arrangement scaled from virtual desktop coordinates. Translate by the minimum X and Y for the diagram only. Preserve aspect ratio, primary indicator and negative offsets. Show each display’s resolution and scaling.
- **Identify displays** shows temporary numbered badges for three seconds. The numbers represent this session only. In presentation mode, use labels only inside settings.
- **Adjust this display** previews anchor, top gap, horizontal offset, compact width, privacy and fullscreen behaviour. Apply immediately with a 15-second undo for layout changes. Never preview private content on a protected screen.
- **Alerts** offers routing order, sounds, quiet hours as a future feature and a synthetic preview. Route previews obey all normal privacy rules.
- **Integrations** shows connection status, available events, setup steps, last event time, test action and disconnect. The test only checks that Island’s own receiver answers, and never counts as a status from a tool. No credential fields are needed for local status reporting.
- **Diagnostics** displays a redacted view and a manual refresh. **Reset layout** leaves privacy restrictions and integrations untouched.

## Visual tokens and motion

| Element | Starting value |
|---|---|
| Surface / main text | `#101820` / `#F5F8FA` |
| Secondary text | `#C2CDD6` |
| Activity / success | `#76DCC4` with activity or check icon |
| Waiting / failure | `#FFD185` / `#FF9E92` with distinct text and icons |
| Typography | Segoe UI Variable or Segoe UI. Body 14 DIPs, metadata 12 DIPs, headings 16 DIPs. |
| Spacing | 4 DIP base, 12 DIP inner gap, at least 32 DIP action targets. |
| Motion | Expand 240 ms, collapse 180 ms. Ease out. The window keeps one size with room for every view. Only the drawn shape and the clickable region change. Turn back from the current shape when interrupted. Private rows disappear at once, not at the end. Stop animations at rest. Respect Windows animation preferences and `motion`. |
| Corners | Half the height for compact state, 18 DIPs for expanded state. |

Support dark, light and Windows high contrast. Provide UI Automation names, keyboard focus indicators, text alternatives for colour and icons, and a single announcement for each alert. Test large text, right-to-left labels, long project aliases and mixed 60/165 Hz displays. No required background blur, acrylic or desktop capture.
