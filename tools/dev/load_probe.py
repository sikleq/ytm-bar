"""Нагрузка программы (без браузера) при игре: несколько замеров подряд на указанных песнях.

python load_probe.py [id песни ...]  -> нужен порт 9333; не запускается поверх игры и когда играет музыка. Звук выключен,
в конце песня и пауза возвращаются.
"""
import ctypes
import json
import subprocess
import sys
import time
from ctypes import wintypes as w

from playwright.sync_api import sync_playwright

SONGS = sys.argv[1:]
u = ctypes.WinDLL("user32")
pid = w.DWORD()
u.GetWindowThreadProcessId(w.HWND(u.GetForegroundWindow()), ctypes.byref(pid))


def ps(cmd):
    return subprocess.check_output(["powershell", "-NoProfile", "-Command", cmd], text=True).strip()


if ps(f"(Get-Process -Id {pid.value}).ProcessName").lower().startswith("dota"):
    sys.exit("идёт игра")
CORES = ctypes.windll.kernel32.GetActiveProcessorCount(0xFFFF)


def load(seconds=10):
    read = lambda: float(ps("(Get-Process YtmBar | Measure-Object -Property CPU -Sum).Sum").replace(",", "."))
    a = read()
    time.sleep(seconds)
    return (read() - a) / seconds * 100


with sync_playwright() as pw:
    b = pw.chromium.connect_over_cdp("http://127.0.0.1:9333", timeout=60000)
    pg = next(x for c in b.contexts for x in c.pages if "music.youtube.com" in x.url)
    st = pg.evaluate("(() => { const s = window.__ytmBar.state(); return { videoId: s.videoId, playlistId: s.playlistId, position: s.position, playing: s.playing }; })()")
    if st["playing"]:
        sys.exit("играет музыка: не запускаю")
    print(f"ядер {CORES}; нагрузка в % одного ядра")
    print("пауза:", [round(load(), 1) for _ in range(2)])
    pg.evaluate("document.querySelector('#movie_player video').muted = true")
    try:
        for song in SONGS or [st["videoId"]]:
            pg.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': song, 'playlistId': st['playlistId'], 'position': 0})})")
            pg.wait_for_timeout(5000)
            pg.evaluate("document.querySelector('#movie_player').playVideo()")
            pg.wait_for_timeout(3000)
            print(pg.evaluate("window.__ytmBar.state().title"), "игра:", [round(load(), 1) for _ in range(3)])
    finally:
        pg.evaluate("document.querySelector('#movie_player').pauseVideo()")
        pg.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': st['videoId'], 'playlistId': st['playlistId'], 'position': st['position']})})")
        pg.wait_for_timeout(4000)
        pg.evaluate("document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false")
        pg.wait_for_timeout(800)
        print("конец:", json.dumps(pg.evaluate("(() => { const s = window.__ytmBar.state(); return [s.title, s.playing, s.muted, s.volume]; })()"), ensure_ascii=False))
