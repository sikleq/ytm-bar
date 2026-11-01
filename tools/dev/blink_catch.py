"""Ловит моргание виджета на паузе: когда блоки резко меняются сами, сохраняет кадры до и после. Ничего не нажимает.

python blink_catch.py [секунд]  -> кадры в tools/dev/blink_*.png.
"""
import ctypes
import subprocess
import sys
import time
from collections import deque
from ctypes import wintypes as w
from pathlib import Path

from PIL import ImageChops, ImageGrab, ImageStat

HERE = Path(__file__).parent
SECONDS = int(sys.argv[1]) if len(sys.argv) > 1 else 160
ROW = (160, 1028, 540, 1080)
u = ctypes.WinDLL("user32")


def game_on_top():
    p = w.DWORD()
    u.GetWindowThreadProcessId(w.HWND(u.GetForegroundWindow()), ctypes.byref(p))
    name = subprocess.check_output(["powershell", "-NoProfile", "-Command", f"(Get-Process -Id {p.value} -ErrorAction SilentlyContinue).ProcessName"], text=True).strip()
    return name.lower().startswith("dota")


buffer = deque(maxlen=4)
t0 = time.time()
prev = None
caught = 0
after = 0
frames = 0
while time.time() - t0 < SECONDS and caught < 3:
    img = ImageGrab.grab(ROW).convert("RGB")
    frames += 1
    if after > 0:
        img.save(HERE / f"blink_{caught}_after{6 - after}.png")
        after -= 1
    elif prev is not None:
        d = max(ImageStat.Stat(ImageChops.difference(prev, img)).mean)
        if d > 4:
            caught += 1
            print(f"скачок {d:.1f} на {time.time() - t0:.1f} с, время {time.strftime('%H:%M:%S')}")
            for i, old in enumerate(buffer):
                old.save(HERE / f"blink_{caught}_before{i}.png")
            img.save(HERE / f"blink_{caught}_at.png")
            after = 6
    buffer.append(img)
    prev = img
    time.sleep(0.03)
print(f"кадров {frames}, поймано {caught}")
