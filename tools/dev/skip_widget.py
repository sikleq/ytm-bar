"""Весь путь переключения от кнопки виджета: нажатие, новое название в виджете, звук и всё, что после него сбивает звук.

Звук на время замера выключен, в конце всё возвращается. Нужен порт 9333; если играет музыка, замер не запускается.
"""
import json
import subprocess
import sys
from pathlib import Path

from playwright.sync_api import sync_playwright

HERE = Path(__file__).parent
COUNT = int(sys.argv[1]) if len(sys.argv) > 1 else 5

ARM = """() => {
  const v = document.querySelector('#movie_player video');
  const log = [];
  window.__skipLog = log;
  window.__skipStop && window.__skipStop();
  const names = ['emptied', 'loadstart', 'loadeddata', 'playing', 'pause', 'seeking', 'waiting'];
  const on = (e) => log.push([e.type, Date.now(), Math.round(v.currentTime * 10) / 10]);
  names.forEach((n) => v.addEventListener(n, on));
  const orig = window.__ytmBar.next;
  window.__ytmBar.next = () => { log.push(['next-start', Date.now(), 0]); const r = orig(); log.push(['next-end', Date.now(), 0]); return r; };
  window.__skipStop = () => { names.forEach((n) => v.removeEventListener(n, on)); window.__ytmBar.next = orig; };
}"""

with sync_playwright() as pw:
    browser = pw.chromium.connect_over_cdp("http://127.0.0.1:9333", timeout=60000)
    page = next(pg for ctx in browser.contexts for pg in ctx.pages if "music.youtube.com" in pg.url)
    start = page.evaluate("(() => { const s = window.__ytmBar.state(); return { videoId: s.videoId, playlistId: s.playlistId, position: s.position, playing: s.playing }; })()")
    print("старт:", json.dumps(start))
    if start["playing"]:
        sys.exit("играет музыка: замер не запускаю")
    page.evaluate("document.querySelector('#movie_player video').muted = true")
    page.evaluate("window.__ytmBar.playPause()")
    page.wait_for_timeout(1500)
    try:
        for _ in range(COUNT):
            page.evaluate(ARM)
            out = subprocess.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(HERE / "widget_next.ps1")],
                                 capture_output=True, text=True, timeout=30).stdout.strip()
            r = json.loads(out)
            page.wait_for_timeout(5000)
            log = page.evaluate("window.__skipLog")
            info = page.evaluate("(() => { const s = window.__ytmBar.state(); return { title: s.title, videoMode: s.videoMode, hasVideo: s.hasVideo }; })()")
            t0 = r["invokeAt"]
            print(json.dumps({
                **info,
                "invokeCallMs": r["invokeDone"] - t0,
                "titleMs": r["titleAt"] - t0 if r.get("titleAt") else None,
                "events": [[n, t - t0, c] for n, t, c in log],
            }, ensure_ascii=False))
    finally:
        page.evaluate("window.__skipStop && window.__skipStop()")
        page.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': start['videoId'], 'playlistId': start['playlistId'], 'position': start['position']})})")
        page.wait_for_timeout(4000)
        page.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false; })()")
        page.wait_for_timeout(800)
        print("конец:", json.dumps(page.evaluate("(() => { const s = window.__ytmBar.state(); return [s.title, s.playing, s.muted, s.volume]; })()"), ensure_ascii=False))
