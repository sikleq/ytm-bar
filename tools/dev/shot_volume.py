"""Ставит громкость (по шкале ползунка сайта), открывает ползунок над блоком громкости и снимает его.

python tools/dev/shot_volume.py [громкость 0..100]
"""
import ctypes
import sys
from ctypes import wintypes
from pathlib import Path

from PIL import ImageGrab
from playwright.sync_api import sync_playwright

volume = int(sys.argv[1]) if len(sys.argv) > 1 else 30
with sync_playwright() as p:
    b = p.chromium.connect_over_cdp("http://127.0.0.1:9333")
    page = next(pg for c in b.contexts for pg in c.pages if "music.youtube.com" in pg.url)
    page.evaluate(f"window.__ytmBar.setVolume({volume})")
    page.wait_for_timeout(800)
    page.evaluate("window.chrome.webview.postMessage({ type: 'command', name: 'toggleVolume' })")
    page.wait_for_timeout(800)
    user32 = ctypes.windll.user32
    user32.FindWindowW.restype = wintypes.HWND
    hwnd = user32.FindWindowW(None, "YTM Bar Volume")
    r = wintypes.RECT()
    user32.GetWindowRect(hwnd, ctypes.byref(r))
    out = Path(__file__).parent / "volume_shot.png"
    img = ImageGrab.grab(bbox=(r.left, r.top, r.right, r.bottom + 50), all_screens=True)
    img.resize((img.width * 2, img.height * 2)).save(out)
    print("volume", volume, "window", r.left, r.top, r.right, r.bottom, out)
    page.evaluate("window.chrome.webview.postMessage({ type: 'command', name: 'toggleVolume' })")
