"""Пауза сразу после переключения трека: держится ли она. Звук выключен, в конце всё возвращается.

python skip_pause.py  -> нужен порт 9333; не запускается, если играет музыка.
"""
import json
import sys

from playwright.sync_api import sync_playwright

ARM = """() => {
  const v = document.querySelector('#movie_player video');
  const log = [];
  window.__pauseLog = log;
  window.__pauseStop && window.__pauseStop();
  const t0 = Date.now();
  const on = (e) => log.push([e.type, Date.now() - t0]);
  ['play', 'playing', 'pause'].forEach((n) => v.addEventListener(n, on));
  window.__pauseStop = () => ['play', 'playing', 'pause'].forEach((n) => v.removeEventListener(n, on));
}"""

with sync_playwright() as pw:
    browser = pw.chromium.connect_over_cdp("http://127.0.0.1:9333", timeout=60000)
    page = next(pg for ctx in browser.contexts for pg in ctx.pages if "music.youtube.com" in pg.url)
    start = page.evaluate("(() => { const s = window.__ytmBar.state(); return { videoId: s.videoId, playlistId: s.playlistId, position: s.position, playing: s.playing }; })()")
    print("старт:", json.dumps(start))
    if start["playing"]:
        sys.exit("играет музыка: не запускаю")
    page.evaluate("document.querySelector('#movie_player video').muted = true; window.__ytmBar.playPause()")
    held = 0
    runs = 0
    try:
        page.wait_for_timeout(1500)
        for delay in [50, 150, 300, 500, 800, 1200, 50, 300]:
            if not page.evaluate("window.__ytmBar.state().playing"):
                page.evaluate("window.__ytmBar.playPause()")
                page.wait_for_timeout(1200)
            page.evaluate(ARM)
            page.evaluate(f"setTimeout(() => window.__ytmBar.next(), 0); setTimeout(() => window.__ytmBar.playPause(), {delay});")
            page.wait_for_timeout(5000)
            s = page.evaluate("(() => { const s = window.__ytmBar.state(); return { playing: s.playing, title: s.title }; })()")
            runs += 1
            held += 0 if s["playing"] else 1
            print(f"пауза через {delay} мс:", "держится" if not s["playing"] else "СНЯТА", s["title"], page.evaluate("window.__pauseLog"))
        print(f"держится {held} из {runs}")
    finally:
        page.evaluate("window.__pauseStop && window.__pauseStop()")
        page.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': start['videoId'], 'playlistId': start['playlistId'], 'position': start['position']})})")
        page.wait_for_timeout(4000)
        page.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false; })()")
        page.wait_for_timeout(800)
        print("конец:", json.dumps(page.evaluate("(() => { const s = window.__ytmBar.state(); return [s.title, s.playing, s.muted, s.volume]; })()"), ensure_ascii=False))
