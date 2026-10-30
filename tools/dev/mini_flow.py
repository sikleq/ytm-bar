"""Полная проверка мини-экрана: играть, команда toggleMini, состояние, снимок области над виджетом, выход."""
import ctypes
import json
import subprocess
import sys
from ctypes import wintypes
from pathlib import Path

from PIL import ImageGrab
from playwright.sync_api import sync_playwright

HERE = Path(__file__).parent
user32 = ctypes.windll.user32


def main_window_rect():
    found = []

    @ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def enum(hwnd, _):
        buf = ctypes.create_unicode_buffer(256)
        user32.GetWindowTextW(hwnd, buf, 256)
        if buf.value == "YTM Bar" and user32.IsWindowVisible(hwnd):
            r = wintypes.RECT()
            user32.GetWindowRect(hwnd, ctypes.byref(r))
            found.append((r.left, r.top, r.right, r.bottom))
        return True

    user32.EnumWindows(enum, 0)
    return found


STATE_JS = """(() => { const s = window.__ytmBar.state(); const v = document.querySelector('#movie_player video');
  const r = v.getBoundingClientRect();
  return { mini: s.mini, videoMode: s.videoMode, playing: s.playing, position: s.position,
           vp: [innerWidth, innerHeight], video: [Math.round(r.x), Math.round(r.y), Math.round(r.width), Math.round(r.height)],
           pageOpen: document.querySelector('ytmusic-player-page').hasAttribute('player-page-open') }; })()"""

with sync_playwright() as p:
    b = p.chromium.connect_over_cdp("http://127.0.0.1:9333")
    page = next(pg for c in b.contexts for pg in c.pages if "music.youtube.com" in pg.url)
    if not page.evaluate("window.__ytmBar.state().playing"):
        page.evaluate("window.__ytmBar.playPause()")
    page.wait_for_timeout(3000)
    print("before:", json.dumps(page.evaluate(STATE_JS)))
    page.evaluate("window.chrome.webview.postMessage({ type: 'command', name: 'toggleMini' })")
    page.wait_for_timeout(5000)
    print("mini:  ", json.dumps(page.evaluate(STATE_JS)))
    rects = main_window_rect()
    print("window:", rects)
    if rects:
        l, t, r, bt = rects[0]
        ImageGrab.grab(bbox=(l - 40, t - 20, r + 40, 1080), all_screens=True).save(HERE / "mini_shot.png")
    if "--keep" not in sys.argv:
        page.evaluate("window.chrome.webview.postMessage({ type: 'command', name: 'exitMini' })")
        page.wait_for_timeout(4000)
        print("after: ", json.dumps(page.evaluate(STATE_JS)))
        print("window:", main_window_rect())
