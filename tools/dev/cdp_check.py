"""Проверка YTM Bar через отладочный порт WebView2: состояние моста, кнопка микса, снимок страницы.

python cdp_check.py [js-выражение]  -> печатает результат выражения (по умолчанию сводка) и сохраняет shot.png
"""
import json
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

HERE = Path(__file__).parent
DEFAULT = """(() => ({
  bridge: typeof window.__ytmBar,
  mixButton: !!document.getElementById('ytm-bar-mix'),
  state: window.__ytmBar ? window.__ytmBar.state() : null,
  signInLink: !!document.querySelector('a[href*="ServiceLogin"]'),
  url: location.href,
}))()"""

expr = sys.argv[1] if len(sys.argv) > 1 else DEFAULT
with sync_playwright() as p:
    browser = p.chromium.connect_over_cdp("http://127.0.0.1:9333")
    page = next(pg for ctx in browser.contexts for pg in ctx.pages if "music.youtube.com" in pg.url)
    result = page.evaluate(expr)
    print(json.dumps(result, ensure_ascii=False, indent=1))
    if page.evaluate("document.visibilityState") == "visible":
        page.screenshot(path=str(HERE / "shot.png"))
