"""Поиск моргания виджета: снимки блоков подряд, резкие скачки при обычной игре и покадрово при смене песни и паузе.

python widget_blink.py [секунд игры]  -> нужен порт 9333; не запускается поверх игры и когда играет музыка. Звук выключен.
"""
import ctypes
import json
import subprocess
import sys
import time
from ctypes import wintypes as w

from PIL import ImageChops, ImageGrab, ImageStat
from playwright.sync_api import sync_playwright

SECONDS = int(sys.argv[1]) if len(sys.argv) > 1 else 90
AREAS = {"конец названия": (420, 1042, 480, 1070), "обложка": (172, 1040, 200, 1068), "кнопки": (490, 1040, 500, 1072)}
ROW = (160, 1036, 540, 1076)

u = ctypes.WinDLL("user32")
p = w.DWORD()
u.GetWindowThreadProcessId(w.HWND(u.GetForegroundWindow()), ctypes.byref(p))
name = subprocess.check_output(["powershell", "-NoProfile", "-Command", f"(Get-Process -Id {p.value}).ProcessName"], text=True).strip()
print("на переднем плане:", name)
if name.lower().startswith("dota"):
    sys.exit("идёт игра: панель не видна")


def grab():
    return ImageGrab.grab(ROW).convert("RGB")


def crop(img, box):
    return img.crop((box[0] - ROW[0], box[1] - ROW[1], box[2] - ROW[0], box[3] - ROW[1]))


def diff(a, b, box):
    return max(ImageStat.Stat(ImageChops.difference(crop(a, box), crop(b, box))).mean)


def frames(seconds, step):
    out = []
    t0 = time.time()
    while time.time() - t0 < seconds:
        out.append((round(time.time() - t0, 2), grab()))
        time.sleep(step)
    return out


def report(label, shots, limit):
    print(label)
    for area, box in AREAS.items():
        jumps = [(shots[i][0], round(diff(shots[i - 1][1], shots[i][1], box), 1)) for i in range(1, len(shots))]
        big = [j for j in jumps if j[1] > limit]
        print(f"  {area}: самый резкий {max(j[1] for j in jumps)}, больше {limit}: {big[:14]}")


with sync_playwright() as pw:
    b = pw.chromium.connect_over_cdp("http://127.0.0.1:9333", timeout=60000)
    pg = next(x for c in b.contexts for x in c.pages if "music.youtube.com" in x.url)
    st = pg.evaluate("(() => { const s = window.__ytmBar.state(); return { videoId: s.videoId, playlistId: s.playlistId, position: s.position, playing: s.playing }; })()")
    if st["playing"]:
        sys.exit("играет музыка: не запускаю")
    pg.evaluate("document.querySelector('#movie_player video').muted = true; window.__ytmBar.playPause()")
    try:
        pg.wait_for_timeout(2500)
        report(f"обычная игра, {SECONDS} с", frames(SECONDS, 0.2), 8)
        for i in range(3):
            pg.evaluate("setTimeout(() => window.__ytmBar.next(), 50)")
            shots = frames(3.5, 0.03)
            report(f"смена песни {i + 1}: {pg.evaluate('window.__ytmBar.state().title')}", shots, 12)
            pg.wait_for_timeout(1500)
        pg.evaluate("setTimeout(() => window.__ytmBar.playPause(), 50)")
        report("пауза", frames(1.5, 0.03), 12)
        pg.evaluate("setTimeout(() => window.__ytmBar.playPause(), 50)")
        report("снова игра", frames(1.5, 0.03), 12)
    finally:
        pg.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': st['videoId'], 'playlistId': st['playlistId'], 'position': st['position']})})")
        pg.wait_for_timeout(4000)
        pg.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false; })()")
        pg.wait_for_timeout(800)
        print("конец:", json.dumps(pg.evaluate("(() => { const s = window.__ytmBar.state(); return [s.title, s.playing, s.muted, s.volume]; })()"), ensure_ascii=False))
