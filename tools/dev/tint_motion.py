"""Плавность перетекания цвета в виджете: снимки полосы блока подряд и самый резкий скачок между соседними кадрами.

python tint_motion.py [секунд]  -> нужен порт 9333; не запускается, если поверх всех игра или играет музыка. Звук выключен.
Плавное движение за 0,2 с меняет цвет на единицы; пересоздание вида давало заметный скачок раз в 15 с.
"""
import ctypes
import json
import subprocess
import sys
import time
from ctypes import wintypes as w

from PIL import ImageChops, ImageGrab, ImageStat
from playwright.sync_api import sync_playwright

SECONDS = int(sys.argv[1]) if len(sys.argv) > 1 else 40
# Правый край блока с названием: там нет текста, обложки и кнопок.
BOX = (420, 1042, 480, 1070)

u = ctypes.WinDLL("user32")
p = w.DWORD()
u.GetWindowThreadProcessId(w.HWND(u.GetForegroundWindow()), ctypes.byref(p))
name = subprocess.check_output(["powershell", "-NoProfile", "-Command", f"(Get-Process -Id {p.value}).ProcessName"], text=True).strip()
print("на переднем плане:", name)
if name.lower().startswith("dota"):
    sys.exit("идёт игра: панель не видна")

with sync_playwright() as pw:
    b = pw.chromium.connect_over_cdp("http://127.0.0.1:9333", timeout=60000)
    pg = next(x for c in b.contexts for x in c.pages if "music.youtube.com" in x.url)
    st = pg.evaluate("(() => { const s = window.__ytmBar.state(); return { videoId: s.videoId, playlistId: s.playlistId, position: s.position, playing: s.playing }; })()")
    if st["playing"]:
        sys.exit("играет музыка: не запускаю")
    pg.evaluate("document.querySelector('#movie_player video').muted = true; window.__ytmBar.playPause()")
    try:
        pg.wait_for_timeout(2500)
        prev = ImageGrab.grab(BOX).convert("RGB")
        t0 = time.time()
        jumps = []
        worst = 0.0
        frames = 0
        while time.time() - t0 < SECONDS:
            time.sleep(0.2)
            cur = ImageGrab.grab(BOX).convert("RGB")
            d = max(ImageStat.Stat(ImageChops.difference(prev, cur)).mean)
            worst = max(worst, d)
            frames += 1
            if d > 3:
                jumps.append((round(time.time() - t0, 1), round(d, 1)))
            prev = cur
        print(f"кадров {frames}, самый резкий скачок {worst:.1f} из 255, скачков больше 3: {jumps}")
        print("--- пауза и снова игра")
        before = ImageStat.Stat(ImageGrab.grab(BOX).convert("RGB")).mean
        pg.evaluate("window.__ytmBar.playPause()")
        pg.wait_for_timeout(700)
        paused = ImageStat.Stat(ImageGrab.grab(BOX).convert("RGB")).mean
        pg.evaluate("window.__ytmBar.playPause()")
        pg.wait_for_timeout(700)
        again = ImageStat.Stat(ImageGrab.grab(BOX).convert("RGB")).mean
        print("цвет:", [round(x) for x in before], [round(x) for x in paused], [round(x) for x in again])
    finally:
        pg.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': st['videoId'], 'playlistId': st['playlistId'], 'position': st['position']})})")
        pg.wait_for_timeout(4000)
        pg.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false; })()")
        pg.wait_for_timeout(800)
        print("конец:", pg.evaluate("(() => { const s = window.__ytmBar.state(); return [s.title, s.playing, s.muted, s.volume]; })()"))
