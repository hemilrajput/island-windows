# Acceptance tests and measurement plan

**Status** These are test specifications. No Windows implementation has been tested. Mark a case passed only after recording the build and evidence.

## Issue #2 · Notch and fixed strip

1. On a personal screen choose Attached notch, Top centre and Dark. Enable Music with a sample track. Check the album thumbnail, centre tabs, transport controls and timeline. Narrow the work area below 420 DIPs. Playback should stack under the title. On a second untrusted display the title, image and colour tint must be absent, including from UI Automation.
2. Switch to Fixed task strip while a card is open. Check the old card closes and its controls release. Leave the pointer over each counter and Tasks. No card should open. Click Tasks with no jobs, then try the tray command and shortcut. Count one board. Escape closes only the focused board.
3. Use one running job plus two unread successes. Check Active 1, Review 0 and Tasks 2. Add a failure and a waiting job. Confirm Review 2. Verify a notice on one display leaves the button at the same coordinates and does not take focus.
4. Open a protected board at 380 × 320. Check the display number, a single unread chip, the reason and the display settings action. Cover the personal screen with a fullscreen app, unplug it, then try Duplicate, lock and Hide all. Verify the personal route disappears and no private row crosses screens.
5. Repeat with the secondary display at negative X and 150% scaling. Restore floating mode and compare saved positions. Run the idle and alert measurements in each style. Use actual Windows captures and fabricated content for the review.

## 1. Executable test data for the geometry policy

Copy the following JSON array into a test resource when implementing `IPlacementPolicy`. Rectangles in these fixtures are `[left, top, right, bottom)` in physical pixels. The requested width, height, horizontal offset and top gap are in DIPs. Use the minimum margin of eight DIPs, nearest rounding with exact halves away from zero, and mathematical floor for centring. A null expected rectangle means NoRoom. Use the [placement rules](MULTI_MONITOR.md).

```json
[
  {"id":"G01","work":[0,0,1920,1040],"dpi":144,"size":[168,36],"anchor":"center","offset":0,"gap":8,"expected":[834,12,1086,66]},
  {"id":"G02","work":[-2560,0,0,1400],"dpi":96,"size":[168,36],"anchor":"center","offset":0,"gap":8,"expected":[-1364,8,-1196,44]},
  {"id":"G03","work":[1920,-400,3000,1480],"dpi":120,"size":[168,36],"anchor":"center","offset":0,"gap":8,"expected":[2355,-390,2565,-345]},
  {"id":"G04","work":[0,-2160,3840,0],"dpi":192,"size":[168,36],"anchor":"center","offset":0,"gap":8,"expected":[1752,-2144,2088,-2072]},
  {"id":"G05","work":[0,48,1920,1080],"dpi":96,"size":[168,36],"anchor":"left","offset":0,"gap":8,"expected":[8,56,176,92]},
  {"id":"G06","work":[-2560,0,0,1400],"dpi":96,"size":[192,36],"anchor":"right","offset":-24,"gap":12,"expected":[-224,12,-32,48]},
  {"id":"G07","work":[0,0,1365,728],"dpi":96,"size":[168,36],"anchor":"center","offset":0,"gap":8,"expected":[598,8,766,44]},
  {"id":"G08","work":[-1280,0,0,960],"dpi":120,"size":[168,36],"anchor":"right","offset":4096,"gap":8,"expected":[-220,10,-10,55]},
  {"id":"G09","work":[0,0,320,240],"dpi":96,"size":[380,320],"anchor":"center","offset":0,"gap":8,"expected":[8,8,312,232]},
  {"id":"G10","work":[0,0,110,80],"dpi":96,"size":[168,36],"anchor":"center","offset":0,"gap":8,"expected":null},
  {"id":"G11","work":[0,0,1920,1040],"dpi":144,"size":[169,37],"anchor":"left","offset":1,"gap":9,"expected":[14,14,268,70]},
  {"id":"G12","work":[-1920,-120,0,920],"dpi":168,"size":[168,36],"anchor":"center","offset":-4096,"gap":8,"expected":[-1906,-106,-1612,-43]},
  {"id":"G13","work":[0,0,1920,1040],"dpi":96,"size":[168,36],"anchor":"leftSide","offset":0,"gap":8,"expected":[8,502,176,538]},
  {"id":"G14","work":[-2560,0,0,1400],"dpi":96,"size":[168,36],"anchor":"rightSide","offset":24,"gap":12,"expected":[-180,706,-12,742]},
  {"id":"G15","work":[1920,-400,3000,1480],"dpi":120,"size":[168,36],"anchor":"leftSide","offset":0,"gap":8,"expected":[1930,517,2140,562]},
  {"id":"G16","work":[0,0,1920,1040],"dpi":144,"size":[168,36],"anchor":"rightSide","offset":-4096,"gap":8,"expected":[1656,12,1908,66]},
  {"id":"G17","work":[-1280,0,0,960],"dpi":120,"size":[168,36],"anchor":"leftSide","offset":4096,"gap":240,"expected":[-980,905,-770,950]}
]
```

Add property tests over legal DPI and coordinate ranges. Every non-null rectangle must be fully inside the inset work area. Translating an entire work area by a signed pixel vector must translate the result by exactly the same vector. Repeated calculations must give exactly the same rectangle. Reject invalid dimensions and nonpositive DPI at the input boundary. For a work area too small for the expanded minimum but ample for the compact panel, the caller should choose the task-window fallback.

## 2. Routing tests with fake displays

Define A as the laptop and primary, B as a left-hand monitor and C as a portrait monitor. Use a fixed clock and a fake display snapshot. Each independent case starts with three enabled, confirmed personal displays, `sourceFirst` routing, sound enabled, no lock, a fresh failure event and no expanded card. Use a new event ID per case unless stated otherwise.

| ID | Change to inputs | Expected presentation |
|---|---|---|
| R01 | Source B, foreground A, pointer C | B gets one banner. A and C only update the shared badge. One sound. |
| R02 | Source B is fullscreen, foreground A | A receives the single alert. B stays hidden. |
| R03 | No source, invalid foreground, cursor on C | C receives the alert. |
| R04 | Source removed, no valid focus or cursor | A receives the alert. |
| R05 | Source B, foreground A, routing foregroundFirst | A receives the alert. |
| R06 | Routing primaryOnly, A disabled | No banner and no sound. Unread item remains. |
| R07 | B is a clone group and source | B shows only generic text. No project alias exists in its UI Automation tree. |
| R08 | Global presentation hide or lock | No overlay, tooltip, tray preview or sound. No delayed burst on resume. |
| R09 | Source B disappears before first presentation, foreground A | One fresh retry to A, at most one sound. |
| R10 | B disappears after first visible frame | No replay on A or C. |
| R11 | Same event delivered twice, or older sequence arrives last | A single accepted transition, one unread task and at most one alert. |
| R12 | Progress updates during a task | No banner or sound. Rendering rate remains bounded. |
| R13 | An expanded card is open on target | Inline indicator, stable selection and no extra overlay window. |
| R14 | Source B, B disabled, C is foreground, A primary | C receives the alert. |
| R15 | No primary or live context, B lies furthest left | B wins by deterministic fallback order. |
| R16 | Event occurred 20 seconds ago | Update the inbox only. No banner or sound. |

## 3. Windows hardware matrix

Start with two real displays. A useful test machine is an Intel Iris Xe laptop and an external 1920 × 1080 monitor. Read the actual refresh rates from Windows. A panel advertised as 165 Hz may be running at 60 or 75 Hz over the current cable. Mixed refresh rates and mixed DPI are independent tests.

| ID | Action | Expected result |
|---|---|---|
| H01 | Extend the desktop, laptop 150% and external 100%. | Two sharp islands, each positioned using its own DPI. |
| H02 | Arrange B left, above and below A. Rotate B to portrait if supported. | No island clips, jumps to the primary or lands in unused space. |
| H03 | Swap primary twice without reconnecting cables. | No profile swap, duplicate host or lost task. |
| H04 | Change one monitor from 100% to 125% to 150% with a card open. | Recalculate once per settled change. No persistent blur or resize loop. |
| H05 | Unplug while hovering, while expanded and during an alert. Repeat 20 times. | Removed window disappears, delayed callbacks do nothing, remaining host still accepts input. |
| H06 | Switch Extend → Duplicate → Extend. | Two logical windows become one generic surface and then return to two with profile restoration where reliable. |
| H07 | Connect two same-model monitors and exchange dock ports. | Do not auto-assign ambiguous identities to a private profile. |
| H08 | Lock, sleep, resume and reconnect a dock. | No early disclosure, old notification burst or orphaned hidden process. |
| H09 | Play a borderless fullscreen video on B and type on A. | B hides while A remains usable. Ordinary maximised windows stay usable. |
| H10 | Change taskbar placement or work area using supported settings. | Position follows work area. No overlap with the reserved strip. |
| H11 | Use a presentation screen and a conferencing app with dummy data. | Verify what the audience sees. Global hide removes overlays, detailed windows and sounds. |
| H12 | Disable every selected display, restart and open tray settings. | Recovery action succeeds without exposing an unselected display. |
| H13 | Move the pointer across a browser tab behind rounded corners. Type in a terminal during alerts. | Invisible space does not take clicks. Input focus and caret remain intact. |
| H14 | Use only the keyboard, Narrator, high contrast, 200% text and reduced motion. | Controls are reachable and named. No text-only colour cues, clipped actions or duplicate announcements. |
| H15 | Relaunch twice and restart Explorer in a test session. | One desktop process and one working tray icon. Exit removes all registered resources. |
| H16 | Attach a third monitor with a different DPI or test through virtual displays. | Window count follows logical surfaces. Log whether evidence is physical or virtual. |
| H17 | Choose **In the taskbar**. Open and close apps, click the taskbar and Start, hover the island, and receive a notification. | The island covers no button, stays visible above the taskbar and never takes focus. The card opens above and stays while the pointer rests on the island's place. |
| H18 | Turn on **Use Island's own taskbar**. Open, switch, minimise and close apps, use every button, then end Island in Task Manager. | Everything does what its name says. Island's bar stays in sight while Start, quick settings and notifications are open. After Island ends, the Windows taskbar is back within a second. |

## 4. Resilience, settings and provider tests

- **F01.** Feed 50 display-change messages in one second and deliberately complete an older scan last. Only the latest generation may alter host state.
- **F02.** Force a buffer-too-small query, display identity denial, zero DPI and a transient empty result. Confirm bounded recovery and no overwrite of saved profiles.
- **F03.** Corrupt settings, interrupt a write, simulate a read-only directory and load a future schema. Preserve the recoverable file, default to privacy, explain the failure and avoid restart loops.
- **F04.** Reserve both hotkeys outside Island. Confirm error visibility and continued tray access.
- **F05.** Simulate 100 events in one second from several sources. Confirm at most one alert per transition, no UI hang, bounded memory, accurate terminal outcomes and an explicit busy reply on overload.
- **F06.** Send partial headers, oversized lengths, unknown fields, invalid encodings and old timestamps from a test client. No command may execute. Ensure denials reveal no private details.
- **F07.** Test another user, a different session and a remote client against an isolated local test receiver. Confirm rejection. Run the app with the pipe already claimed and verify that status input stays off.
- **F08.** Simulate a waiting agent, an unrelated subagent finishing and a subsequent real turn completion. No false successful build and no automatic permission response.
- **F09.** Exit Island during a failed build. The wrapper must exit with the original nonzero code. Repeating the test with a successful build must return zero.
- **F10.** Disconnect an integration after the user edits the same hook file. Verify unrelated content survives and no duplicate registration is left.
- **F11.** Use a fake secret in an unapproved field, a test project path and a simulated tool prompt. Search UI, automation names, logs, preferences and exports for leaks.
- **F12.** Start the app twice, once with a disabled provider, then cycle 50 synthetic topologies. Track orphan hosts, timers and listeners through shutdown.

## 5. Proposed engineering targets

These targets are design goals. They are not measurements or performance claims.

| Measure | Initial goal | How to measure |
|---|---|---|
| Cold launch | First usable island in 2 seconds on the reference machine | Five Release launches after sign-in. Record median and slowest. |
| Idle CPU | Under 0.5% of total machine capacity on two displays | Two-minute warm-up, then ten minutes sampled once per second. Keep the desktop still. |
| Private working set | Under 120 MiB on two compact displays | Record median and peak. Track private commit and GPU usage separately. |
| Hover response | First visible change within 100 ms after configured delay, p95 | Trigger 50 controlled entries. Keep delay separate from render time. |
| Event delivery | Under 250 ms p95 for unqueued fresh events | Time from receiver acceptance to actual first presentation. Report queue delay separately. |
| Display change | Correct final layout within 2 seconds of the last stable change | Time 20 changes. Record OS settling time separately. |
| Cleanup | No net increase in live Island host count after 20 reconnects | Compare host, timer and subscription counts at equal topology. Investigate sustained handle or memory growth. |

If a budget is missed, capture a trace in the same configuration and identify the cause. Compare a single monitor, two compact monitors, an open panel and a busy source. Establish the baseline before changing renderers.

## 6. Test record template

| Field | Value to fill in |
|---|---|
| Case, date, build and commit | Pending |
| OS build, CPU and GPU driver | Pending |
| Monitor arrangement, DPI and refresh rates | Pending |
| Content privacy, display mode and routing | Pending |
| Test type | Unit / simulated / virtual display / physical hardware |
| Steps and expected result | Pending |
| Actual result and sanitised evidence | Pending |
| Status | Not run / pass / fail / blocked |
| Issue ID and retest date | Pending |

Record untested hardware combinations as coverage gaps. Do not substitute a scripted layout test for an actual docking or visibility check.
