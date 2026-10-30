"""Выполняет действие в YTM Bar и смотрит, какой запрос /youtubei/v1/next уходит на сервер.

python cdp_mix_probe.py [js-действие]   (по умолчанию нажимает кнопку «Микс»)
"""
import gzip
import json
import sys

from playwright.sync_api import sync_playwright

ACTION = sys.argv[1] if len(sys.argv) > 1 else "document.getElementById('ytm-bar-mix').click()"
FIELDS = ("title", "position", "playlistId", "playing")

with sync_playwright() as p:
    browser = p.chromium.connect_over_cdp("http://127.0.0.1:9333")
    page = next(pg for ctx in browser.contexts for pg in ctx.pages if "music.youtube.com" in pg.url)
    seen = []

    def on_request(req):
        if "/youtubei/v1/next" not in req.url:
            return
        raw = req.post_data_buffer or b""
        if raw[:2] == b"\x1f\x8b":
            raw = gzip.decompress(raw)
        try:
            body = json.loads(raw)
        except ValueError:
            return
        seen.append({k: body.get(k) for k in ("videoId", "playlistId", "params")})

    page.on("request", on_request)
    before = page.evaluate("window.__ytmBar.state()")
    page.evaluate(ACTION)
    page.wait_for_timeout(6000)
    after = page.evaluate("window.__ytmBar.state()")
    queue = page.evaluate(
        "[...document.querySelectorAll('ytmusic-player-queue-item .song-title')].slice(0,5).map(e => e.textContent.trim())")
    print(json.dumps({"requests": seen,
                      "before": {k: before[k] for k in FIELDS},
                      "after": {k: after[k] for k in FIELDS},
                      "queue": queue}, ensure_ascii=False, indent=1))
