"""The real program, seen from the outside: it has to find the hog, and it must not be one itself.

python tests/whole.py          only what nobody notices: no windows, no load
python tests/whole.py visible  everything, with windows, real keys and a full processor. For GitHub, not while you're using the PC.
"""

import ctypes
import json
import os
import subprocess
import sys
import tempfile
import time
from ctypes import wintypes
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
APP = str(ROOT / "out" / "Culprit.exe")
VISIBLE = "visible" in sys.argv
data = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
env = dict(os.environ, CULPRIT_DATA=data.name)
user32, kernel32 = ctypes.WinDLL("user32"), ctypes.WinDLL("kernel32")
kernel32.OpenProcess.restype = wintypes.HANDLE
user32.GetForegroundWindow.restype = wintypes.HWND
bad = 0


def check(ok, what):
    global bad
    bad += not ok
    print(("ok     " if ok else "WRONG  ") + what, flush=True)


def until(what, seconds=12):
    end = time.time() + seconds
    while time.time() < end:
        if what():
            return True
        time.sleep(0.2)
    return False


def windows(title):
    found = []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def each(window, _):
        text = ctypes.create_unicode_buffer(200)
        user32.GetWindowTextW(window, text, 200)
        if text.value == title and user32.IsWindowVisible(window):
            found.append(window)
        return True

    user32.EnumWindows(each, 0)
    return found


def cases():
    try:
        return json.loads((Path(data.name) / "cases.json").read_text("utf-8"))
    except (OSError, ValueError):
        return []


def picture(name):
    from PIL import ImageGrab
    (ROOT / "out" / "shots").mkdir(parents=True, exist_ok=True)
    ImageGrab.grab().save(ROOT / "out" / "shots" / name)


def keys(*codes):
    for code in codes:
        user32.keybd_event(code, 0, 0, 0)
    for code in reversed(codes):
        user32.keybd_event(code, 0, 2, 0)


app = subprocess.Popen([APP] if VISIBLE else [APP, "--tray"], env=env)
try:
    if VISIBLE:
        check(until(lambda: windows("Culprit")), "the window opens")
        time.sleep(4)
        picture("screen-window.png")

    # how much it needs while nothing happens
    time.sleep(3)
    # Counted in cycles. The normal times only see who is running 64 times a second, and miss something this short.
    handle = wintypes.HANDLE(kernel32.OpenProcess(0x1000, False, app.pid))
    mine = wintypes.HANDLE(kernel32.OpenProcess(0x1000, False, os.getpid()))

    def cycles(process):
        count = ctypes.c_ulonglong()
        kernel32.QueryProcessCycleTime(process, ctypes.byref(count))
        return count.value

    before, start = cycles(mine), time.perf_counter()
    while time.perf_counter() - start < 0.5:
        pass
    second = (cycles(mine) - before) * 2  # what one busy core does in a second
    before = cycles(handle)
    time.sleep(12)
    load = (cycles(handle) - before) / second / 12 * 100
    check(load < 5, f"quiet in the background: {load:.2f}% of one processor core")

    if VISIBLE:
        hog = subprocess.Popen([str(ROOT / "out" / "Hog.exe"), "14", str(os.cpu_count())])
        time.sleep(10)
        front = user32.GetForegroundWindow()
        subprocess.run([APP, "--ask"], env=env, timeout=20)
        check(until(lambda: windows("Culprit verdict")), "--ask shows the verdict")
        check(until(lambda: cases()), "the verdict is written down")
        time.sleep(3)
        picture("screen-verdict.png")
        check([c["name"] for c in cases()] == ["Hungry Hog"], f"it was the hog: {[(c['name'], c['what']) for c in cases()]}")
        check(user32.GetForegroundWindow() == front, "the verdict doesn't take the keyboard away")
        hog.wait(30)
        # In a game the pointer is in the middle of the screen, right where the verdict is.
        user32.SetCursorPos(user32.GetSystemMetrics(0) // 2, user32.GetSystemMetrics(1) // 2)
        if windows("Culprit verdict"):
            keys(0x11, 0x10, 0x78)  # Ctrl+Shift+F9
            check(until(lambda: not windows("Culprit verdict"), 3), "the shortcut takes the verdict away again")
        time.sleep(1)
        keys(0x11, 0x10, 0x78)
        check(until(lambda: windows("Culprit verdict")), "the real shortcut works")
        time.sleep(1)
        check(len(cases()) == 1, "asking twice about the same lag counts once")
        check(until(lambda: not windows("Culprit verdict"), 25), "the verdict goes away by itself")

    subprocess.run([APP, "--quit"], env=env, timeout=20)
    check(until(lambda: app.poll() is not None), "--quit ends it")
    log = Path(data.name) / "problems.log"
    check(not log.exists() or VISIBLE, "nothing went wrong on the way" + (": " + log.read_text("utf-8")[:1500] if log.exists() else ""))
finally:
    if app.poll() is None:
        app.kill()
print("All good." if not bad else f"{bad} wrong.")
sys.exit(bool(bad))
