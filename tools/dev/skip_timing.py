"""Замер переключения трека: от команды до нового названия, до смены песни на сайте и до звука.

python skip_timing.py [сколько раз]  -> звук на время замера выключен; в конце пауза и возврат на исходную песню.
Нужен отладочный порт 9333. Показывает, видна ли страница: спрятанная страница работает с торможением таймеров.
"""
import json
import sys

from playwright.sync_api import sync_playwright

COUNT = int(sys.argv[1]) if len(sys.argv) > 1 else 3

# Ждёт события: state() показал новый id (название в виджете), mediaSession сменился (песня на сайте), время пошло (звук).
PROBE = """async () => {
  const v = document.querySelector('#movie_player video');
  const before = window.__ytmBar.state();
  const title0 = navigator.mediaSession.metadata && navigator.mediaSession.metadata.title;
  const t0 = performance.now();
  let shown = null, site = null, audio = null, emptied = null;
  const onEmptied = () => { if (emptied === null) emptied = performance.now() - t0; };
  v.addEventListener('emptied', onEmptied);
  const started = v.currentTime;
  const ok = window.__ytmBar.next();
  await new Promise((done) => {
    const tick = () => {
      const now = performance.now() - t0;
      const s = window.__ytmBar.state();
      if (shown === null && s.videoId !== before.videoId) shown = now;
      const md = navigator.mediaSession.metadata;
      if (site === null && md && md.title !== title0) site = now;
      if (audio === null && site !== null && !v.paused && v.readyState >= 3 && v.currentTime > 0 && v.currentTime < 3) audio = now;
      if ((audio !== null && shown !== null) || now > 15000) done();
      else requestAnimationFrame(tick);
    };
    const timer = setInterval(tick, 25);
    const stop = done;
    done = () => { clearInterval(timer); stop(); };
    tick();
  });
  v.removeEventListener('emptied', onEmptied);
  const r = (x) => x === null ? null : Math.round(x);
  return { ok, visibility: document.visibilityState, title: window.__ytmBar.state().title,
           shownMs: r(shown), emptiedMs: r(emptied), siteMs: r(site), audioMs: r(audio) };
}"""

with sync_playwright() as p:
    browser = p.chromium.connect_over_cdp("http://127.0.0.1:9333")
    page = next(pg for ctx in browser.contexts for pg in ctx.pages if "music.youtube.com" in pg.url)
    start = page.evaluate("(() => { const s = window.__ytmBar.state(); return { videoId: s.videoId, playlistId: s.playlistId, position: s.position, playing: s.playing }; })()")
    print("старт:", json.dumps(start, ensure_ascii=False))
    if start["playing"]:
        sys.exit("играет музыка: замер не запускаю, чтобы не мешать")
    page.evaluate("document.querySelector('#movie_player video').muted = true")
    page.evaluate("window.__ytmBar.playPause()")
    page.wait_for_timeout(2000)
    for _ in range(COUNT):
        print(json.dumps(page.evaluate(PROBE), ensure_ascii=False))
        page.wait_for_timeout(1500)
    page.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': start['videoId'], 'playlistId': start['playlistId'], 'position': start['position']})})")
    page.wait_for_timeout(4000)
    page.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false; })()")
    page.wait_for_timeout(1000)
    print("конец:", json.dumps(page.evaluate("(() => { const s = window.__ytmBar.state(); return { title: s.title, playing: s.playing, muted: s.muted, volume: s.volume }; })()"), ensure_ascii=False))
