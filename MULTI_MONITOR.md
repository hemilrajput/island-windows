# Multi-monitor design

**Owner of the display algorithm · D01-D03, U02, E01**

The central rule is one managed island window per enabled, independently addressable Windows desktop surface. A physical panel and a logical screen are different concepts. In Windows Duplicate mode both panels display the same pixels. Showing separate content on each requires Extend mode.

## 1. Display modes and terminology

| Term | Definition |
|---|---|
| Surface | A positive-sized logical desktop rectangle enumerated in the current interactive session. |
| Target | A physical or virtual output associated with a display configuration path. Several targets can share a source in clone mode. |
| Session ID for a surface | An opaque runtime identifier assigned by the registry, valid only while that display instance is live. Never a persisted handle. |
| Profile ID | A locally generated UUID used to recall settings for a recognised display. |
| Eligible | Enabled by display mode, present, usable, unlocked and permitted by fullscreen and presentation rules for the requested action. |
| Work area | Windows’ usable rectangle on one monitor, in signed virtual desktop pixels. Use it for island placement. |
| Monitor bounds | Full monitor rectangle in the same space. Use it for overlap and fullscreen checks. |

Modes are `all`, `primary` and `selected`. The first is the default. In `selected`, only saved, matched profiles with `enabled=true` are candidates. Profiles with `enabled=false` always win over automatic selection. In `all` and `primary`, newly discovered screens start in generic privacy mode until the user identifies them. In `selected` they stay off. If there is no eligible island, retain the tray and offer display settings. Never disclose information by silently enabling a disabled screen.

| Scenario | Expected behaviour |
|---|---|
| Laptop only | One compact island on the laptop. |
| Laptop plus two extended displays | Three independent windows, each with its own scale, position, privacy and hover state. |
| Laptop cloned to projector | One content surface. Force generic mode for every clone group, even when a saved member normally shows details. |
| Extended display plus cloned pair | Two surfaces. Only the cloned pair is forced to generic mode. |
| Lid closed, external desktop still active | Reconcile to remaining surfaces. Do not treat the desktop origin as the laptop. |
| RDP or changing GPU state | Keep remote and uncertain displays generic. Do not overwrite local desktop profiles. |
| No usable surface | Suspend windows and timers, retain shared tasks and await a valid refresh. |

## 2. Discover a complete display snapshot

Run native calls in a consistent PerMonitorV2 context. See [SETUP.md](SETUP.md) for the manifest and [REFERENCES.md](REFERENCES.md) for Win32 contracts.

1. Call `EnumDisplayMonitors(NULL, NULL, ...)`. For every handle, read `GetMonitorInfoW` with correctly sized `MONITORINFOEXW`. Collect device name, `rcMonitor`, `rcWork` and primary flag. Ignore invalid rectangles. Exclude known mirroring-driver pseudo-displays, without dropping a valid RDP desktop solely because it is virtual.
2. Enrich with `GetDisplayConfigBufferSizes` and `QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS)`. Pass matching flags and a null topology ID for this query. If the buffer becomes too small, resample sizes and retry up to three times. Preserve partial identity as unknown on failure.
3. Resolve the source GDI name and target device information via `DisplayConfigGetDeviceInfo`. Join `viewGdiDeviceName` to the monitor’s device name without case sensitivity. Group target paths by source adapter and source ID within the snapshot. Use the actual desktop rectangles for geometry.
4. A shared source with several active targets is a clone group. Create **one** island for the surface. Avoid treating two same-model screens, equal resolutions or shared coordinates alone as proof of cloning. If duplicate rectangles cannot be disambiguated, show one generic island for that ambiguous region and retry.
5. When identity lookup is unsupported, fall back to enumerated geometry for this session only. A failed name lookup must not destroy a usable display or grant it permission to show private content.
6. On a transient enumeration failure, mark the snapshot unreliable, hide affected islands, and retry after 250 ms, 500 ms and 1 s. Keep the last known profiles. After the retries, expose a tray refresh action and listen for the next system change. Never busy-loop.

### Profile matching

- To maintain live windows, prefer an unchanged, unambiguous target mapping. Otherwise use still-valid session evidence from the same snapshot generation. Handles can be recycled.
- For persistent matching, use an opaque local fingerprint of a unique target device path together with available model identity. Store no raw serial number or monitor path in logs. A display path can change after a dock change or driver reinstall.
- A target path is a matching hint, not proof of ownership. Do not identify a screen by `DISPLAY1`, ordinal number, primary status, EDID model alone, resolution or last known position.
- If two profiles collide, the path changed, a device is unknown or the session is remote, show generic content only. Offer **Identify displays** and **Assign saved profile**. Require an explicit selection and a fresh privacy choice before showing details.
- When two connected displays report the same model, exchanging their ports can exchange their paths. Restore the saved layout but keep both generic. A display without a model identity also stays generic.
- A clone group must not overwrite the individual members’ profiles. Restore their own preferences only after Extend mode returns and matching succeeds.

## 3. Placement and DPI

Use WPF device-independent pixels (DIPs) for configuration and layout. Keep native coordinates in physical pixels in a per-monitor-aware context. Virtual coordinates may be negative. Rectangles have exclusive right and bottom edges. Never scale the desktop origin by the local DPI.

1. Construct the new HWND hidden and non-activating. Place it inside the intended monitor before first presentation using a small provisional rectangle. Read `GetDpiForWindow` on that target HWND. A zero result means an invalid handle, so discard that operation.
2. Let WPF process DPI changes. Observe `WM_DPICHANGED`, allow the framework to apply the suggested rectangle, then schedule one position correction on the dispatcher after the change. Do not apply the suggested rectangle twice. Use the new HWND DPI and current work area.
3. Compute the final physical rectangle below. Use `SetWindowPos` with `SWP_NOACTIVATE`. Set topmost policy only at initialisation or a policy change. Preserve z-order during normal movement. Flexible WPF content fills the final client bounds. Avoid a second writer that also sets WPF `Left` and `Top`.
4. During expansion keep the top of the small island stable and grow downward, also on a side unless the card would leave the work area. Animate internal content instead of resizing the native window every frame. Restrict the hit region to visible controls.

### Normative formula

The input work area is `[L,T,R,B)`. Convert every configured length with `px(d) = roundAwayFromZero(d × dpi / 96)`. Use the DPI obtained for the current HWND. The offset is signed. Positive means right on the top edge and down on a side. All arithmetic uses a wide signed intermediate type.

```text
edge = px(8)
availableWidth  = R - L - 2 * edge
availableHeight = B - T - 2 * edge
if availableWidth < px(96) or availableHeight < px(28):
    return NoRoom
width  = min(px(requestedWidthDip), availableWidth)
height = min(px(requestedHeightDip), availableHeight)
center = L + floor(((R - L) - width) / 2)
anchorX = choose(left = L + edge, center = center, right = R - edge - width)
x = clamp(anchorX + px(offsetXDip), L + edge, R - edge - width)
y = clamp(T + px(topGapDip), T + edge, B - edge - height)
if shape is attached:
    y = T
if anchor is leftSide or rightSide:
    gap  = 0 if shape is attached else px(topGapDip)
    x    = choose(left = L + gap, right = R - gap - width)
    if shape is floating:
        x = clamp(x, L + edge, R - edge - width)
    rest = min(px(small island height), availableHeight)
    room = clamp(px(tallest card height), height, availableHeight)   # height itself for the small island and banner
    mid  = T + floor(((B - T) - rest) / 2) + px(offsetXDip)
    y    = clamp(mid, T + edge, B - edge - room)
    y    = max(y, clamp(mid, T + edge, B - edge - rest) + rest - height)   # a short card still covers the small island
return [x, y, x + width, y + height)
```

Use `topGapDip=8`, `compactWidthDip=168` and `compactHeightDip=36` by default. An expanded panel is 580 DIPs wide and as tall as its open page needs, up to 720. The window reserves the full size, and only the drawn shape and the clickable region follow the page. If its usable area is under `280 × 160` DIPs, keep the compact island and offer the normal accessible task window through the tray. For a smaller but usable expanded panel, wrap text and provide internal scrolling. NoRoom means suppress that surface until it has adequate space.

### In the taskbar

With the `taskbar` style the small island and the banner lie on the Windows taskbar, in a part without buttons. Island lays its own window over that part. It does not change the taskbar or put anything into it.

- The part before the first button comes first, if it holds 232 DIPs. Otherwise the widest free part counts, and there the island sits at the right end. It keeps 8 DIPs to the sides and 4 above and below.
- The card opens above the taskbar, 8 DIPs from it and in line with the small island, so it covers no button. The place the pointer came from keeps it open.
- A banner is 40 DIPs high. With less than 240 DIPs of width it comes up above the taskbar instead.
- When a taskbar is full, hides by itself, was not read or does not exist on a display, the island lies above the bottom edge of the work area.
- Where the buttons are is read through assistive technology when a window opens, closes or becomes active, half a second later. Only places are read, never names. There is no polling.
- Using the taskbar brings it to the front. Island then goes back above it.

### Island's own taskbar

Each display with a Windows taskbar along the bottom can get a bar of Island's own, with exactly the same place and size. It is a passive window above the original. Windows lifts its taskbar over every app while Start or a panel is open, so the original is see-through as long as the bar covers it, and clicks go through it. Windows keeps reserving the room, and its keys and panels keep working. When the bar closes the original is visible again at once. When Island ends without a chance to do that, a small guard process does it. Without a running guard the original is never made see-through. Full-screen apps, the lock screen and **Hide all** take the bar away. The island's free part is then the one between the apps and the time, at least 264 DIPs wide, and the island sits at its right end.

### Worked examples

| Display | Work area in px | DPI | Compact size in px | Top-left in px |
|---|---|---:|---|---|
| Laptop, 150% | `[0,0,1920,1040)` | 144 | 252 × 54 | `(834,12)` |
| Left monitor, 100% | `[-2560,0,0,1400)` | 96 | 168 × 36 | `(-1364,8)` |
| Portrait, 125% | `[1920,-400,3000,1480)` | 120 | 210 × 45 | `(2355,-390)` |
| Above laptop, 200% | `[0,-2160,3840,0)` | 192 | 336 × 72 | `(1752,-2144)` |

The laptop calculation uses `(1920 - 252) / 2 = 834`. The external left-hand screen uses `-2560 + (2560 - 168) / 2 = -1364`. Never clamp a valid negative X or Y to zero.

## 4. Reconcile changes safely

Use a hidden **top-level** message recipient that remains alive even when no island is visible. A message-only HWND does not receive every broadcast. Observe display, work-area and device changes, per-window DPI changes, session lock and unlock, power resume and manual refresh. Treat each notification as a hint to enumerate again.

```mermaid
flowchart TD
    A[System change] --> B[Invalidate current generation]
    B --> C[Coalesce repeated changes]
    C --> D[Read display snapshot]
    D --> E{Snapshot usable?}
    E -->|No| F[Hide uncertain surfaces]
    F --> G[Bounded retry]
    G --> D
    E -->|Yes| H[Match profiles and diff windows]
    H --> I[Remove lost windows]
    I --> J[Place and update retained windows]
    J --> K[Create missing windows]
    K --> L[Publish routing snapshot]
```

- Coalesce bursts for 150 ms with a 750 ms maximum wait. A new event increments the requested generation. Keep at most one scan active. Drop results older than the requested generation and schedule the latest pending scan.
- Lock, presentation hide and suspected clone transitions invalidate detailed content immediately, before debouncing. Keep text redacted until a new snapshot confirms it is safe. A change notification may arrive after Windows starts mirroring, so users must activate presentation mode **before** sharing sensitive screens.
- Run the window diff on the WPF dispatcher. Mark departed surfaces unroutable first. Cancel their hover timers, animations and subscriptions. Dispose native hooks, then close those windows. Keep all task data in the shared store.
- Publish the new routing snapshot only after placement. During a scan, accept task state updates but do not send them to stale windows. Reconsider only unpresented events younger than five seconds.
- Collapse the removed screen’s expanded card. Do not pop it open on the laptop. If a banner was already displayed, do not replay it or its sound.
- Reapplying the same snapshot must create no windows, move no unchanged windows and create no additional subscriptions.

## 5. Alert routing

A shared inbox is distinct from a transient banner. Every visible island may show the same unread count. Only one eligible surface can present a given banner. A generic screen can show a neutral status such as “Task needs attention”. It cannot show a project alias or open a detailed card.

### Candidate order

For default `sourceFirst` routing:

1. Resolve a trusted, live source window to the monitor with the greatest overlap. Revalidate process instance and window ownership immediately before using it. An incoming payload can never declare an HWND.
2. Use the most recent non-Island foreground window if still valid. Exclude the tray, desktop, shell and overlay windows.
3. Use the pointer’s monitor if the pointer is on a real display.
4. Use the primary display.
5. Use the remaining eligible displays sorted by left position, then top, then local runtime ID.

Visit each candidate once. Skip disabled, hidden, locked, unavailable and suppressed displays. Generic privacy restricts content, never routes a detailed alert to a projector. If `foregroundFirst` is selected, exchange steps 1 and 2. For `primaryOnly` routing, consider only the primary and queue silently if it is unavailable. Display mode and routing policy are separate settings.

| Event | Shared state | Banner | Sound |
|---|---|---|---|
| Started or progress | Update existing task | None | None |
| Waiting for input | Update and mark unread once per transition | One neutral prompt or detailed notice | Optional once |
| Failure | Mark terminal and unread | One failure banner | Optional once |
| Success or completed turn | Mark unread and preserve true outcome | One short status | Optional once |
| Cancelled or stale | Update only | None | None |
| Duplicate or old sequence | No change | None | None |

Use one dispatcher-owned routing decision per accepted transition. Reserve the event ID before enqueuing presentation. A recipient that disappears before the first visible frame permits one fresh routing attempt within the five-second freshness period. Commit delivered state on first display and play sound only after that commit. With no eligible recipient, store the unread result silently. Never release a burst of old alerts after a game, lock or presentation ends.

## 6. Fullscreen and privacy policy

- Consider the current foreground window and recent still-visible top-level candidates on each display. Use foreground and location-change notifications and re-evaluate on topology changes. Exclude minimized, cloaked, shell, tool and Island windows. Bounding rectangles are a heuristic.
- Compare visible frame bounds with each monitor’s full bounds, not its work area. A borderless window covering a display within two physical pixels on all sides is a fullscreen candidate. Exclude an ordinary maximized window with normal borders, including on an auto-hidden taskbar. A spanning fullscreen window can suppress more than one display.
- Default behaviour hides the island on each occupied display. Other displays continue working. Provide a per-display override for false positives. Never inject into games or claim exclusive-fullscreen compatibility.
- Global hide, lock or secure desktop takes precedence over all other states. Then apply selected/disabled rules, usable geometry, fullscreen hide and content privacy. Presentation mode hides all islands, closes detailed task windows and mutes app sounds. Resume without auto-opening anything.
- See [TEST_PLAN.md](TEST_PLAN.md) for fault cases and exact fixture outputs.
