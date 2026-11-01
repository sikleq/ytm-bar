"""Из чего складывается переключение: разбор отметки времени внутри next() и сравнение со способом без кнопки сайта.

Звук на время замера выключен, в конце всё возвращается. Нужен порт 9333; если играет музыка, замер не запускается.
"""
import json
import sys

from playwright.sync_api import sync_playwright

# Способ передаётся строкой JS. Длинные задачи главного потока собираются наблюдателем.
PROBE = """async (how) => {
  const v = document.querySelector('#movie_player video');
  const p = document.querySelector('#movie_player');
  const title0 = navigator.mediaSession.metadata && navigator.mediaSession.metadata.title;
  const id0 = p.getVideoData().video_id;
  const long = [];
  const po = new PerformanceObserver((l) => l.getEntries().forEach((e) => long.push(Math.round(e.duration))));
  po.observe({ entryTypes: ['longtask'] });
  const t0 = performance.now();
  const tq = performance.now();
  document.querySelectorAll('ytmusic-player-queue ytmusic-player-queue-item').forEach((i) => { const el = i.querySelector('.song-title'); return el && el.textContent; });
  const queueMs = performance.now() - tq;
  const ts = performance.now();
  window.__ytmBar.state();
  const stateMs = performance.now() - ts;
  const tc = performance.now();
  if (how === 'button') document.querySelector('ytmusic-player-bar .next-button').click();
  else p.nextVideo();
  const callMs = performance.now() - tc;
  let idAt = null, site = null, audio = null;
  await new Promise((done) => {
    const timer = setInterval(() => {
      const now = performance.now() - t0;
      if (idAt === null && p.getVideoData().video_id !== id0) idAt = now;
      const md = navigator.mediaSession.metadata;
      if (site === null && md && md.title !== title0) site = now;
      if (audio === null && idAt !== null && !v.paused && v.readyState >= 3 && v.currentTime > 0 && v.currentTime < 3) audio = now;
      if (audio !== null || now > 12000) { clearInterval(timer); done(); }
    }, 15);
  });
  po.disconnect();
  const r = (x) => x === null ? null : Math.round(x);
  const selected = [...document.querySelectorAll('ytmusic-player-queue ytmusic-player-queue-item[selected]')].map((i) => { const el = i.querySelector('.song-title'); return el ? el.textContent.trim() : ''; });
  return { how, queueMs: r(queueMs), stateMs: r(stateMs), callMs: r(callMs), idMs: r(idAt), siteMs: r(site), audioMs: r(audio), long,
    title: md0(), selected: selected.slice(0, 3) };
  function md0() { const m = navigator.mediaSession.metadata; return m && m.title; }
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
    for how in ["button", "api", "button", "api", "button", "api"]:
        print(json.dumps(page.evaluate(PROBE, how), ensure_ascii=False))
        page.wait_for_timeout(1500)
    page.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': start['videoId'], 'playlistId': start['playlistId'], 'position': start['position']})})")
    page.wait_for_timeout(4000)
    page.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false; })()")
    page.wait_for_timeout(800)
    print("конец:", json.dumps(page.evaluate("(() => { const s = window.__ytmBar.state(); return [s.title, s.playing, s.muted, s.volume]; })()"), ensure_ascii=False))
