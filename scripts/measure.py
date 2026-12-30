"""Measures a Release build of Island against the budgets in TEST_PLAN.md section 5.

  python measure.py quick <Island.Desktop.exe>   launches, hover and alerts (about 3 minutes)
  python measure.py idle  <Island.Desktop.exe>   2 minute warm-up, then 10 minutes idle

Exit Island first. "quick" moves the mouse pointer and stops moving it as soon as you do. Alerts need
Claude Code enabled in Island's settings. Only made-up events are sent, and Island is left running.
"""
import ctypes as C, ctypes.wintypes as W, hashlib, json, math, os, statistics, subprocess, sys, threading, time, uuid

u, k, g, ps, a = C.windll.user32, C.windll.kernel32, C.windll.gdi32, C.windll.psapi, C.windll.advapi32
u.SetProcessDpiAwarenessContext.argtypes = [C.c_void_p]; u.SetProcessDpiAwarenessContext(-4)
u.PostMessageW.argtypes = [W.HWND, W.UINT, W.WPARAM, W.LPARAM]
u.GetDC.restype = W.HDC; g.GetPixel.argtypes = [W.HDC, C.c_int, C.c_int]; u.ReleaseDC.argtypes = [W.HWND, W.HDC]
u.GetDpiForWindow.argtypes = [W.HWND]; u.GetWindowRect.argtypes = [W.HWND, C.c_void_p]
k.CreateFileW.restype = W.HANDLE
k.CreateFileW.argtypes = [W.LPCWSTR, W.DWORD, W.DWORD, C.c_void_p, W.DWORD, W.DWORD, W.HANDLE]
k.WriteFile.argtypes = k.ReadFile.argtypes = [W.HANDLE, C.c_void_p, W.DWORD, C.POINTER(W.DWORD), C.c_void_p]
k.CloseHandle.argtypes = [W.HANDLE]
PROC = C.WINFUNCTYPE(W.BOOL, W.HWND, W.LPARAM)
clock = time.perf_counter
k.timeBeginPeriod = C.windll.winmm.timeBeginPeriod; k.timeBeginPeriod(1)


class Memory(C.Structure):  # PROCESS_MEMORY_COUNTERS_EX2
    _fields_ = [('cb', W.DWORD), ('faults', W.DWORD)] + [(n, C.c_size_t) for n in (
        'peak_ws', 'ws', 'a', 'b', 'c', 'd', 'pagefile', 'peak_pagefile', 'private', 'private_ws')] + [('shared', C.c_uint64)]


def px(dip, dpi): return (2 * dip * dpi + 96) // 192


def windows(pid):
    found = []
    def visit(h, _):
        owner = W.DWORD(); u.GetWindowThreadProcessId(h, C.byref(owner))
        if owner.value == pid:
            title = C.create_unicode_buffer(64); u.GetWindowTextW(h, title, 64)
            r = W.RECT(); u.GetWindowRect(h, C.byref(r))
            found.append((h, title.value, bool(u.IsWindowVisible(h)), (r.left, r.top, r.right, r.bottom)))
        return True
    u.EnumWindows(PROC(visit), 0)
    return found


def islands(pid): return {w[0]: w[3] for w in windows(pid) if w[1] == 'Island' and w[2]}
def width(h, r): return round((r[2] - r[0]) * 96 / u.GetDpiForWindow(h))
def resources(p):
    n = W.DWORD(); k.GetProcessHandleCount(int(p._handle), C.byref(n))
    return dict(handles=n.value, user=u.GetGuiResources(int(p._handle), 1), gdi=u.GetGuiResources(int(p._handle), 0))


def memory(p):
    m = Memory(); m.cb = C.sizeof(m)
    if not ps.GetProcessMemoryInfo(int(p._handle), C.byref(m), m.cb): raise C.WinError()
    return m


def cpu(p):
    t = [W.FILETIME() for _ in range(4)]; k.GetProcessTimes(int(p._handle), *map(C.byref, t))
    return sum((x.dwHighDateTime << 32 | x.dwLowDateTime) / 1e7 for x in t[2:])


def launch(exe):
    """Time until every island is visible and its middle has stopped changing, so it has been drawn."""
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
            u.ReleaseDC(None, dc); return p, (drawn - t) * 1000
        time.sleep(.005)
    raise SystemExit('Island did not show on every display. Is it already running or hidden?')


def close(p):
    shell = [w[0] for w in windows(p.pid) if w[1] == 'Island.Shell'][0]
    u.PostMessageW(shell, 0x10, 0, 0); return p.wait(10)


def wait_change(pid, before, wanted, points, limit=2):
    """Returns ms until a window has the wanted width, and until a pixel inside it has changed."""
    dc = u.GetDC(None); base = {h: g.GetPixel(dc, *points[h]) for h in before}; t = clock(); moved = None
    try:
        while clock() - t < limit:
            for h in before:
                r = W.RECT(); u.GetWindowRect(h, C.byref(r))
                if width(h, (r.left, r.top, r.right, r.bottom)) != wanted: continue
                moved = moved or clock()
                if g.GetPixel(dc, *points[h]) != base[h]: return t, moved, clock(), h
            time.sleep(.001)
        return t, moved, None, None
    finally: u.ReleaseDC(None, dc)


def settle(pid, seconds=8):
    end = clock() + seconds
    while clock() < end:
        now = islands(pid)
        if len(now) == u.GetSystemMetrics(80) and all(width(h, r) == 168 for h, r in now.items()): return now
        time.sleep(.02)
    return None


def points(now, dx, dy):  # Outside the compact shape but inside the larger one.
    return {h: ((r[0] + r[2]) // 2 + px(dx, u.GetDpiForWindow(h)), r[1] + px(dy, u.GetDpiForWindow(h))) for h, r in now.items()}


def pipe_name():
    sid = subprocess.run(['whoami', '/user', '/fo', 'csv', '/nh'], capture_output=True, text=True).stdout.split('"')[3]
    session = W.DWORD(); k.ProcessIdToSessionId(os.getpid(), C.byref(session))
    return rf'\\.\pipe\Island.Agent.v1.{session.value}.{hashlib.sha256(sid.encode()).digest()[:8].hex()}'


def send(name, event, turn):
    body = json.dumps(dict(version=1, provider='claudeCode', session='0' * 32, turn=turn, event=event)).encode()
    h = k.CreateFileW(name, 0x0012019B, 0, None, 3, 0, None)
    if h in (None, W.HANDLE(-1).value): raise SystemExit('No receiver. Turn on Claude Code in Island settings.')
    n = W.DWORD(); frame = len(body).to_bytes(4, 'little') + body; buffer = C.create_string_buffer(516)
    k.WriteFile(h, frame, len(frame), C.byref(n), None); k.ReadFile(h, buffer, 516, C.byref(n), None); k.CloseHandle(h)
    return b'accepted' in buffer.raw


def summary(label, values, missed=0):
    if not values: print(f'{label}: no samples, missed {missed}'); return
    v = sorted(values)
    print(f'{label}: n={len(v)} median={statistics.median(v):.0f} p95={v[math.ceil(.95 * len(v)) - 1]:.0f} max={v[-1]:.0f} ms, missed {missed}', flush=True)


def quick(exe):
    times = []
    for i in range(5):
        p, ms = launch(exe); times.append(ms)
        if i < 4: time.sleep(1); close(p)
    summary('Launch to islands on every display (warm)', times)
    time.sleep(2); before = resources(p)

    home = W.POINT(); u.GetCursorPos(C.byref(home)); expected = (home.x, home.y); shown, drawn, missed, stopped = [], [], 0, False
    def user_moved():
        q = W.POINT(); u.GetCursorPos(C.byref(q)); return abs(q.x - expected[0]) + abs(q.y - expected[1]) > 3
    for i in range(50):
        now = settle(p.pid, 3)
        if user_moved(): stopped = True; break
        if not now: missed += 1; continue
        h = sorted(now)[i % len(now)]; r = now[h]; spot = points(now, 0, 200)
        expected = ((r[0] + r[2]) // 2, (r[1] + r[3]) // 2); u.SetCursorPos(*expected)
        t, moved, seen, _ = wait_change(p.pid, {h: r}, 380, spot, 1.5)
        if user_moved(): stopped = True; break
        if moved: shown.append((moved - t) * 1000 - 220)
        if seen: drawn.append((seen - t) * 1000 - 220)
        else: missed += 1
        expected = (expected[0], r[1] + px(600, u.GetDpiForWindow(h))); u.SetCursorPos(*expected)
    if not stopped: u.SetCursorPos(home.x, home.y)
    else: print('Hover stopped early because the mouse was used.')
    summary('Hover after the 220 ms delay, window resized', shown); summary('Hover after the 220 ms delay, pixels changed', drawn, missed)

    name = pipe_name(); shown, drawn, missed = [], [], 0
    for _ in range(20):
        now = settle(p.pid)
        if not now: missed += 1; continue
        time.sleep(.3); turn = uuid.uuid4().hex; spot = points(now, 130, 28)
        result = {}
        w = threading.Thread(target=lambda: result.update(r=wait_change(p.pid, now, 320, spot, 2))); w.start(); time.sleep(.05)
        t = clock(); ok = send(name, 'finished', turn); w.join(); _, moved, seen, _ = result['r']
        if ok and moved: shown.append((moved - t) * 1000)
        if ok and seen: drawn.append((seen - t) * 1000)
        else: missed += 1
    summary('Alert from send to banner window', shown); summary('Alert from send to pixels changed', drawn, missed)
    settle(p.pid); print('Resources before', before, 'after', resources(p))
    close(p); p, _ = launch(exe); print('Island is running with an empty inbox, pid', p.pid)


def idle(exe):
    p, _ = launch(exe); time.sleep(120); cores = os.cpu_count(); before = resources(p)
    private_ws, commit, load = [], [], []; start = last = cpu(p); began = then = clock()
    for i in range(600):
        time.sleep(max(0, began + i + 1 - clock())); now, t = cpu(p), clock(); m = memory(p)
        load.append((now - last) / (t - then) / cores * 100); last, then = now, t
        private_ws.append(m.private_ws / 2**20); commit.append(m.private / 2**20)
    print(f'Idle CPU of the whole machine: mean {(last - start) / (then - began) / cores * 100:.4f}%, highest second {max(load):.3f}%, seconds with any CPU {sum(x > 0 for x in load)}/600')
    print(f'Private working set MiB: median {statistics.median(private_ws):.1f}, peak {max(private_ws):.1f}, first {private_ws[0]:.1f}, last {private_ws[-1]:.1f}')
    print(f'Private commit MiB: median {statistics.median(commit):.1f}, peak {max(commit):.1f}')
    print('Resources before', before, 'after', resources(p), 'displays', u.GetSystemMetrics(80), 'pid', p.pid)


if __name__ == '__main__':
    if len(sys.argv) != 3 or sys.argv[1] not in ('quick', 'idle'): raise SystemExit(__doc__)
    {'quick': quick, 'idle': idle}[sys.argv[1]](os.path.abspath(sys.argv[2]))
