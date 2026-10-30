"""Состояние мини-экрана клипа в YTM Bar: страница (через CDP) и окно (через Win32)."""
import ctypes
import json
from ctypes import wintypes

from playwright.sync_api import sync_playwright

JS = """(() => {
  const s = window.__ytmBar.state();
  const v = document.querySelector('#movie_player video');
  const r = v.getBoundingClientRect();
  const t = document.querySelector('ytmusic-av-toggle');
  return {
    mini: s.mini, videoMode: s.videoMode, hasVideo: s.hasVideo, playing: s.playing,
    cls: document.documentElement.className, vp: [innerWidth, innerHeight],
    video: [Math.round(r.x), Math.round(r.y), Math.round(r.width), Math.round(r.height)],
    videoSize: [v.videoWidth, v.videoHeight],
    toggle: t && [...t.attributes].map(a => a.name + '=' + a.value).filter(x => /mode|video|audio/.test(x)),
    pageOpen: document.querySelector('ytmusic-player-page').hasAttribute('player-page-open'),
  };
})()"""

with sync_playwright() as p:
    b = p.chromium.connect_over_cdp("http://127.0.0.1:9333")
    page = next(pg for c in b.contexts for pg in c.pages if "music.youtube.com" in pg.url)
    print(json.dumps(page.evaluate(JS), ensure_ascii=False, indent=1))

user32 = ctypes.windll.user32
found = []


@ctypes.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
def enum(hwnd, _):
    buf = ctypes.create_unicode_buffer(256)
    user32.GetWindowTextW(hwnd, buf, 256)
    if buf.value == "YTM Bar":
        r = wintypes.RECT()
        user32.GetWindowRect(hwnd, ctypes.byref(r))
        found.append({"visible": bool(user32.IsWindowVisible(hwnd)), "rect": [r.left, r.top, r.right, r.bottom]})
    return True


user32.EnumWindows(enum, 0)
print("main window:", found)
