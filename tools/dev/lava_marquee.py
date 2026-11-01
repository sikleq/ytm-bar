"""Проверка лавовой лампы и бегущей строки: раскадровка панели и расход процессора на паузе и при игре.

python lava_marquee.py  -> tools/dev/lava_strip.png. Нужен порт 9333; не запускается поверх игры и когда играет музыка. Звук выключен.
"""
import ctypes
import json
import subprocess
import sys
import time
from ctypes import wintypes as w
from pathlib import Path

from PIL import Image, ImageGrab
from playwright.sync_api import sync_playwright

HERE = Path(__file__).parent
ROW = (160, 1036, 700, 1076)
u = ctypes.WinDLL("user32")
pid = w.DWORD()
u.GetWindowThreadProcessId(w.HWND(u.GetForegroundWindow()), ctypes.byref(pid))


def ps(cmd):
    return subprocess.check_output(["powershell", "-NoProfile", "-Command", cmd], text=True).strip()


if ps(f"(Get-Process -Id {pid.value}).ProcessName").lower().startswith("dota"):
    sys.exit("идёт игра")


def cpu_seconds():
    return float(ps("(Get-Process YtmBar | Measure-Object -Property CPU -Sum).Sum").replace(",", "."))


def cpu_load(seconds):
    a = cpu_seconds()
    time.sleep(seconds)
    return (cpu_seconds() - a) / seconds * 100 / (ctypes.windll.kernel32.GetActiveProcessorCount(0xFFFF) or 1)


with sync_playwright() as pw:
    b = pw.chromium.connect_over_cdp("http://127.0.0.1:9333", timeout=60000)
    pg = next(x for c in b.contexts for x in c.pages if "music.youtube.com" in x.url)
    st = pg.evaluate("(() => { const s = window.__ytmBar.state(); return { videoId: s.videoId, playlistId: s.playlistId, position: s.position, playing: s.playing, title: s.title }; })()")
    print(json.dumps(st, ensure_ascii=False))
    if st["playing"]:
        sys.exit("играет музыка: не запускаю")
    print(f"пауза: процессор {cpu_load(12):.2f}% всех ядер")
    pg.evaluate("document.querySelector('#movie_player video').muted = true; window.__ytmBar.playPause()")
    try:
        frames = []
        t0 = time.time()
        for _ in range(16):
            frames.append(ImageGrab.grab(ROW).convert("RGB"))
            time.sleep(1.5)
        print(f"раскадровка заняла {time.time() - t0:.1f} с")
        print(f"игра: процессор {cpu_load(15):.2f}% всех ядер")
        w_, h_ = frames[0].size
        strip = Image.new("RGB", (w_, h_ * len(frames)))
        for i, f in enumerate(frames):
            strip.paste(f, (0, h_ * i))
        strip.save(HERE / "lava_strip.png")
    finally:
        pg.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); })()")
        pg.wait_for_timeout(1000)
        pg.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': st['videoId'], 'playlistId': st['playlistId'], 'position': st['position']})})")
        pg.wait_for_timeout(3000)
        pg.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false; })()")
        pg.wait_for_timeout(800)
        print("конец:", json.dumps(pg.evaluate("(() => { const s = window.__ytmBar.state(); return [s.title, s.playing, s.muted, s.volume]; })()"), ensure_ascii=False))
