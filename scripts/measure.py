"""Measures a Release build of Island against the budgets in TEST_PLAN.md section 5.

  python measure.py alerts   <Island.Desktop.exe> [events=100]  launches, then alert delivery (about 8 minutes)
  python measure.py hands-off <Island.Desktop.exe>  hover and Tasks window; moves the pointer and takes focus
  python measure.py displays <Island.Desktop.exe> [changes=20]  switches two screens between Duplicate and Extend
  python measure.py idle     <Island.Desktop.exe> [runs=1]  per run: 2 minute warm-up, then 600 one-second samples

Exit Island first. Alerts need Claude Code enabled in Island's settings. Only made-up events are sent, and Island
is left running. Sizes and delays come from the running app and its settings, so changed preferences are fine.
Samples are saved as numbers only, in the folder named by ISLAND_MEASURE_OUT or the current one.
"Pixels changed" is a screen-capture proxy: composition is included, the monitor's own delay is not.
"""
import glob, ctypes as C, ctypes.wintypes as W, csv, hashlib, json, math, os, statistics, subprocess, sys, threading, time, uuid

u, k, g, ps, a = C.windll.user32, C.windll.kernel32, C.windll.gdi32, C.windll.psapi, C.windll.advapi32
u.SetProcessDpiAwarenessContext.argtypes = [C.c_void_p]; u.SetProcessDpiAwarenessContext(-4)
u.PostMessageW.argtypes = [W.HWND, W.UINT, W.WPARAM, W.LPARAM]
u.GetDC.restype = W.HDC; g.GetPixel.argtypes = [W.HDC, C.c_int, C.c_int]; u.ReleaseDC.argtypes = [W.HWND, W.HDC]
u.GetDpiForWindow.argtypes = [W.HWND]; u.GetWindowRect.argtypes = u.GetWindowRgnBox.argtypes = [W.HWND, C.c_void_p]
k.CreateFileW.restype = W.HANDLE
k.CreateFileW.argtypes = [W.LPCWSTR, W.DWORD, W.DWORD, C.c_void_p, W.DWORD, W.DWORD, W.HANDLE]
k.WriteFile.argtypes = k.ReadFile.argtypes = [W.HANDLE, C.c_void_p, W.DWORD, C.POINTER(W.DWORD), C.c_void_p]
k.CloseHandle.argtypes = [W.HANDLE]
g.GetDeviceCaps.argtypes = [W.HDC, C.c_int]
PROC = C.WINFUNCTYPE(W.BOOL, W.HWND, W.LPARAM)
MONITOR = C.WINFUNCTYPE(W.BOOL, W.HMONITOR, W.HDC, C.c_void_p, W.LPARAM)
u.EnumDisplayMonitors.argtypes = [W.HDC, C.c_void_p, MONITOR, W.LPARAM]; u.GetMonitorInfoW.argtypes = [W.HMONITOR, C.c_void_p]
u.SetDisplayConfig.argtypes = [W.UINT, C.c_void_p, W.UINT, C.c_void_p, W.UINT]
clock = time.perf_counter
k.timeBeginPeriod = C.windll.winmm.timeBeginPeriod; k.timeBeginPeriod(1)


u.CreateWindowExW.restype = W.HWND
u.CreateWindowExW.argtypes = [W.DWORD, W.LPCWSTR, W.LPCWSTR, W.DWORD] + [C.c_int] * 4 + [W.HWND, W.HMENU, W.HINSTANCE, W.LPVOID]
u.SetWindowPos.argtypes = [W.HWND, W.HWND] + [C.c_int] * 4 + [W.UINT]
u.MonitorFromWindow.argtypes = [W.HWND, W.DWORD]; u.MonitorFromWindow.restype = W.HMONITOR


class Memory(C.Structure):  # PROCESS_MEMORY_COUNTERS_EX2
    _fields_ = [('cb', W.DWORD), ('faults', W.DWORD)] + [(n, C.c_size_t) for n in (
        'peak_ws', 'ws', 'a', 'b', 'c', 'd', 'pagefile', 'peak_pagefile', 'private', 'private_ws')] + [('shared', C.c_uint64)]


def px(dip, dpi): return (2 * dip * dpi + 96) // 192


def bounds(h):  # Island's window has room for every view, so its region is what can be seen.
    r, box = W.RECT(), W.RECT(); u.GetWindowRect(h, C.byref(r))
    if u.GetWindowRgnBox(h, C.byref(box)): return r.left + box.left, r.top + box.top, r.left + box.right, r.top + box.bottom
    return r.left, r.top, r.right, r.bottom


def windows(pid):
    found = []
    def visit(h, _):
        owner = W.DWORD(); u.GetWindowThreadProcessId(h, C.byref(owner))
        if owner.value == pid:
            title = C.create_unicode_buffer(64); u.GetWindowTextW(h, title, 64)
            found.append((h, title.value, bool(u.IsWindowVisible(h)), bounds(h)))
        return True
    u.EnumWindows(PROC(visit), 0)
    return found


def islands(pid): return {w[0]: w[3] for w in windows(pid) if w[1] == 'Island' and w[2]}
def check(ok, what):
    if not ok: raise SystemExit(f'INVALID RUN: {what} failed ({C.GetLastError()}).')


def resources(p):
    n = W.DWORD(); check(k.GetProcessHandleCount(int(p._handle), C.byref(n)), 'handle count')
    counts = [u.GetGuiResources(int(p._handle), kind) for kind in (1, 0)]; check(all(counts), 'GUI resource count')
    return dict(handles=n.value, user=counts[0], gdi=counts[1])


def memory(p):
    m = Memory(); m.cb = C.sizeof(m)
    check(ps.GetProcessMemoryInfo(int(p._handle), C.byref(m), m.cb) and m.private_ws, 'memory counter')
    return m


def cpu(p):
    t = [W.FILETIME() for _ in range(4)]; check(k.GetProcessTimes(int(p._handle), *map(C.byref, t)), 'CPU counter')
    return sum((x.dwHighDateTime << 32 | x.dwLowDateTime) / 1e7 for x in t[2:])


def settings():
    try:
        with open(os.path.join(os.environ['LOCALAPPDATA'], 'Island', 'settings.json'), encoding='utf-8') as f: return json.load(f)
    except FileNotFoundError: return {}


def describe():
    s = settings(); on = [n for n, v in s.get('integrations', {}).items() if v]
    hz = u.GetDC(None); rate = g.GetDeviceCaps(hz, 116); u.ReleaseDC(None, hz)
    print(f"{time.strftime('%Y-%m-%d %H:%M')} displays {u.GetSystemMetrics(80)}, main refresh {rate} Hz, "
          f"{os.cpu_count()} logical processors, integrations {on or 'none'}, saved displays {len(s.get('profiles', []))}")


def save(name, header, rows):
    path = os.path.join(os.environ.get('ISLAND_MEASURE_OUT', '.'), f"{name}-{time.strftime('%H%M%S')}.csv")
    with open(path, 'w', newline='') as f: w = csv.writer(f); w.writerow(header); w.writerows(rows)
    print('Samples:', os.path.basename(path), flush=True)


def launch(exe):
    """Time until every island is visible and its middle has stopped changing. Also returns their resting bounds."""
    t = clock(); p = subprocess.Popen([exe])
    while clock() - t < 10:
        now = islands(p.pid)
        if len(now) >= u.GetSystemMetrics(80):
            spots = [(r[0] + px(24, u.GetDpiForWindow(h)), (r[1] + r[3]) // 2) for h, r in now.items()]
            dc = u.GetDC(None); drawn = clock(); last = None; end = drawn + .6
            while clock() < end:
                pixels = [g.GetPixel(dc, *s) for s in spots]
                if last is not None and pixels != last: drawn = clock()
                last = pixels; time.sleep(.002)
            u.ReleaseDC(None, dc); return p, (drawn - t) * 1000, islands(p.pid)
        time.sleep(.005)
    raise SystemExit('Island did not show on every display. Is it already running, hidden or off on a display?')


def shell(p): return [w[0] for w in windows(p.pid) if w[1] == 'Island.Shell'][0]
def close(p): u.PostMessageW(shell(p), 0x10, 0, 0); return p.wait(10)


def point(h, r, dx, dy):  # DIPs from the middle of the island's top edge.
    dpi = u.GetDpiForWindow(h); return (r[0] + r[2]) // 2 + px(dx, dpi), r[1] + px(dy, dpi)


def wait_change(rest, limit):
    """First island that leaves its resting bounds, and when a pixel just below its resting shape changed.
    The shape grows from there, so this is the first visible change and not the end of the motion."""
    dc = u.GetDC(None); spot = {h: ((r[0] + r[2]) // 2, r[3] + px(3, u.GetDpiForWindow(h))) for h, r in rest.items()}
    base = {h: g.GetPixel(dc, *q) for h, q in spot.items()}; t = clock(); moved = {}
    try:
        while clock() - t < limit:
            for h, resting in rest.items():
                if bounds(h) == resting: continue
                moved.setdefault(h, clock())
                if g.GetPixel(dc, *spot[h]) != base[h]: return t, moved[h], clock(), h
            time.sleep(.001)
        return t, next(iter(moved.values()), None), None, next(iter(moved), None)
    finally: u.ReleaseDC(None, dc)


def settle(p, rest, seconds=8):
    end = clock() + seconds
    while clock() < end:
        if islands(p.pid) == rest: return True
        time.sleep(.02)
    return False


def pipe_name():
    sid = subprocess.run(['whoami', '/user', '/fo', 'csv', '/nh'], capture_output=True, text=True).stdout.split('"')[3]
    session = W.DWORD(); k.ProcessIdToSessionId(os.getpid(), C.byref(session))
    return rf'\\.\pipe\Island.Agent.v1.{session.value}.{hashlib.sha256(sid.encode()).digest()[:8].hex()}'


def send(name, event, turn):
    body = json.dumps(dict(version=1, provider='claudeCode', session='0' * 32, turn=turn, event=event)).encode()
    h = k.CreateFileW(name, 0x0012019B, 0, None, 3, 0, None)
    if h in (None, W.HANDLE(-1).value): raise SystemExit('No receiver. Turn on Claude Code in Island settings.')
    n = W.DWORD(); frame = len(body).to_bytes(4, 'little') + body; buffer = C.create_string_buffer(516)
    ok = k.WriteFile(h, frame, len(frame), C.byref(n), None) and k.ReadFile(h, buffer, 516, C.byref(n), None); k.CloseHandle(h)
    return bool(ok) and b'"accepted"' in buffer.raw


def p95(values): return sorted(values)[math.ceil(.95 * len(values)) - 1]
def summary(label, values, unit='ms'):
    print(f'{label}: ' + (f'n={len(values)} median {statistics.median(values):.0f}, p95 {p95(values):.0f}, max {max(values):.0f} {unit}'
                          if values else 'no samples'), flush=True)


def pump():
    m = W.MSG()
    while u.PeekMessageW(C.byref(m), None, 0, 0, 1): u.DispatchMessageW(C.byref(m))


def alerts(exe, count):
    times = []
    for i in range(5):
        p, ms, rest = launch(exe); times.append(ms)
        if i < 4: time.sleep(1); close(p)
    summary('Launch to islands on every display (warm)', times); time.sleep(2); before = resources(p)

    # This script's own window is the source, so the display that should show each alert is known.
    order = sorted(rest, key=lambda h: rest[h]); monitor = lambda h: u.MonitorFromWindow(h, 2)
    source = u.CreateWindowExW(0, 'Static', 'Island measurement', 0x90C00000, 0, 0, 220, 60, None, None, None, None); check(source, 'source window')
    name, rows = pipe_name(), []
    for i in range(count):
        target = order[i % len(order)]; r = rest[target]
        u.SetWindowPos(source, None, r[0], r[1] + px(500, u.GetDpiForWindow(target)), 220, 60, 0x14); pump()
        if not settle(p, rest): rows.append((i, order.index(target), None, None, None, None, 'island busy or hidden')); continue
        time.sleep(.3); pump(); result = {}
        w = threading.Thread(target=lambda: result.update(r=wait_change(rest, 2))); w.start(); time.sleep(.05)
        t = clock(); ok = send(name, 'finished', uuid.uuid4().hex); replied = clock(); w.join(); _, moved, seen, shown = result['r']
        since = lambda x, start: None if x is None else round((x - start) * 1000, 1)
        note = 'refused' if not ok else 'nothing shown' if shown is None else 'no pixel change' if seen is None \
            else '' if monitor(shown) == monitor(source) else 'wrong display'
        rows.append((i, order.index(target), None if shown is None else order.index(shown), since(replied, t), since(moved, t), since(seen, t), note))
    u.DestroyWindow(source)
    good = [r for r in rows if not r[6]]
    print(f'Alerts sent {count}, shown on the expected display {len(good)}, problems:', {n: sum(r[6] == n for r in rows) for n in {r[6] for r in rows} if n} or 'none')
    summary('Send to pixels changed (includes acceptance)', [r[5] for r in good])
    summary('Reply to pixels changed (excludes acceptance)', [r[5] - r[3] for r in good])
    summary('Send to reply', [r[3] for r in good]); save('alerts', ['event', 'expected', 'actual', 'reply_ms', 'window_ms', 'pixels_ms', 'problem'], rows)
    settle(p, rest); print('Resources before', before, 'after', resources(p))
    folder = os.path.dirname(os.path.abspath(exe))
    beside = os.path.join(folder, 'island.exe')  # An installed copy.
    build = os.path.dirname(folder).replace('Island.Desktop', 'Island.Cli')  # The two projects target different Windows versions.
    cli = beside if os.path.exists(beside) else max(glob.glob(os.path.join(build, '*', 'island.exe')), key=os.path.getmtime)
    if os.path.exists(cli):
        cost = []
        for _ in range(20): t = clock(); subprocess.run([cli, 'hook', 'claude'], input=b'{}', check=True); cost.append((clock() - t) * 1000)
        summary('Separate cost of one hook process', cost)
    close(p); p, _, _ = launch(exe); print('Island is running with an empty inbox, pid', p.pid)


def hands_off(exe, _):
    p, _, rest = launch(exe); time.sleep(3); delay = settings().get('hoverOpenMs', 220); order = sorted(rest, key=lambda h: rest[h])
    q = W.POINT(); u.GetCursorPos(C.byref(q)); home = expected = (q.x, q.y); times, missed = [], 0
    def moved_by_user(): u.GetCursorPos(C.byref(q)); return abs(q.x - expected[0]) + abs(q.y - expected[1]) > 3
    for i in range(50):
        settle(p, rest, 3)
        if moved_by_user(): print('Stopped early because the mouse was used.'); break
        h = order[i % len(order)]; expected = point(h, rest[h], 0, 18); u.SetCursorPos(*expected)
        t, _, seen, _ = wait_change({h: rest[h]}, delay / 1000 + 1)
        if moved_by_user(): print('Stopped early because the mouse was used.'); break
        if seen: times.append((seen - t) * 1000 - delay)
        else: missed += 1
        expected = point(h, rest[h], 0, 600); u.SetCursorPos(*expected)
    else: u.SetCursorPos(*home)
    summary(f'Hover to pixels changed, after the {delay} ms delay', times); print('Hover missed', missed)
    times = []; top = shell(p)
    for i in range(100):
        t = clock(); u.PostMessageW(top, 0x312, 1, 0); found = None
        while found is None and clock() - t < 2:
            found = next((w for w in windows(p.pid) if w[1] == 'Island Tasks' and w[2]), None); time.sleep(.001)
        if found is None: continue
        C.windll.dwmapi.DwmFlush(); times.append((clock() - t) * 1000); time.sleep(.05)
        u.PostMessageW(found[0], 0x10, 0, 0)
        while any(w[1] == 'Island Tasks' and w[2] for w in windows(p.pid)): time.sleep(.01)
    summary('Shortcut to Tasks window visible and composed', times); print('Tasks missed', 100 - len(times)); print('pid', p.pid)


def monitors():
    found = []
    def visit(m, _dc, _r, _l):
        i = (C.c_ulong * 10)(40); check(u.GetMonitorInfoW(m, i), 'monitor info')
        found.append((tuple(C.c_long(v).value for v in i[1:5]), tuple(C.c_long(v).value for v in i[5:9]))); return True
    u.EnumDisplayMonitors(None, None, MONITOR(visit), 0)
    return sorted(found)


def placed(pid, screens):
    """One island per monitor, centred at the default gap. Needs the default position settings."""
    shown = list(islands(pid).items())
    def fits(area, h, r):
        dpi = u.GetDpiForWindow(h); return abs(r[0] + r[2] - area[0] - area[2]) <= 4 and r[1] == area[1] + px(8, dpi) and r[3] - r[1] == px(36, dpi)
    return len(shown) == len(screens) and all(any(fits(work, h, r) for h, r in shown) for _, work in screens)


def displays(exe, changes):
    home = monitors()
    if len(home) != 2: raise SystemExit('Needs two extended displays.')
    if settings().get('profiles'): raise SystemExit('Needs default positions: no saved displays.')
    p, _, _ = launch(exe); time.sleep(3); check(placed(p.pid, home), 'starting layout'); before = resources(p); rows = []
    try:
        for i in range(changes):
            clone = i % 2 == 0; t = clock()
            check(u.SetDisplayConfig(0, None, 0, None, 0x80 | (2 if clone else 4)) == 0, 'display switch')
            seen, changed, right = monitors(), clock(), None
            while clock() - t < 12 and (right is None or clock() - right < 1.5):  # It must also stay correct.
                now = monitors()
                if now != seen: seen, changed, right = now, clock(), None
                if not placed(p.pid, now): right = None
                elif right is None: right = clock()
                time.sleep(.005)
            ok = right is not None and (len(seen) == 1 if clone else seen == home)
            rows.append((i, 'duplicate' if clone else 'extend', round((changed - t) * 1000), round((right - changed) * 1000) if ok else None))
    finally:
        if monitors() != home: u.SetDisplayConfig(0, None, 0, None, 0x84); time.sleep(5)
    good = [r for r in rows if r[3] is not None]
    print(f'Display changes {changes}, settled correctly {len(good)}, screens restored {monitors() == home}')
    summary('Switch until Windows stops changing the layout', [r[2] for r in rows])
    summary('Last layout change to correct islands', [r[3] for r in good])
    print('Resources before', before, 'after', resources(p), 'pid', p.pid); save('displays', ['change', 'mode', 'windows_ms', 'island_ms'], rows)


def idle(exe, runs):
    cores = os.cpu_count()
    for run in range(1, runs + 1):
        p, _, _ = launch(exe); time.sleep(120); before = resources(p); rows = []
        start = last = cpu(p); began = then = clock()
        for i in range(600):
            time.sleep(max(0, began + i + 1 - clock())); check(p.poll() is None, 'Island exited; sampling')
            now, t, m = cpu(p), clock(), memory(p)
            rows.append((i + 1, round(t - then, 3), round((now - last) / (t - then) / cores * 100, 4), round(m.private_ws / 2**20, 2), round(m.private / 2**20, 2)))
            last, then = now, t
        late = sum(r[1] > 1.5 for r in rows); load, ws, commit = ([r[c] for r in rows] for c in (2, 3, 4))
        print(f'Run {run}: 600 samples, {late} late' + (' (the PC slept or was very busy: repeat this run)' if late else ''))
        print(f'  CPU of the whole machine: mean {(last - start) / (then - began) / cores * 100:.4f}%, p95 {p95(load):.3f}%, max {max(load):.3f}%, seconds with any {sum(x > 0 for x in load)}')
        print(f'  Private working set MiB: median {statistics.median(ws):.1f}, p95 {p95(ws):.1f}, max {max(ws):.1f}, first {ws[0]:.1f}, last {ws[-1]:.1f}')
        print(f'  Private commit MiB: median {statistics.median(commit):.1f}, max {max(commit):.1f}')
        print('  Resources before', before, 'after', resources(p)); save(f'idle-{run}', ['second', 'interval_s', 'cpu_percent', 'private_ws_mib', 'commit_mib'], rows)
        if run < runs: close(p)
    print('Island is running, pid', p.pid)


if __name__ == '__main__':
    commands = {'alerts': (alerts, 100), 'hands-off': (hands_off, 0), 'displays': (displays, 20), 'idle': (idle, 1)}
    if len(sys.argv) not in (3, 4) or sys.argv[1] not in commands: raise SystemExit(__doc__)
    command, default = commands[sys.argv[1]]; describe()
    command(os.path.abspath(sys.argv[2]), int(sys.argv[3]) if len(sys.argv) == 4 else default)
