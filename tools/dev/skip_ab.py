"""Сравнение переключения трека: стекло в окне включено и выключено. Звук на время замера выключен, в конце всё возвращается.

python skip_ab.py [сколько раз]  -> нужен порт 9333; если играет музыка, замер не запускается.
"""
import json
import statistics
import sys

from playwright.sync_api import sync_playwright

COUNT = int(sys.argv[1]) if len(sys.argv) > 1 else 5
GLASS = "ytm-bar-glass"

PROBE = """async () => {
  const v = document.querySelector('#movie_player video');
  const title0 = navigator.mediaSession.metadata && navigator.mediaSession.metadata.title;
  const t0 = performance.now();
  let site = null, audio = null;
  window.__ytmBar.next();
  const clickMs = performance.now() - t0;
  await new Promise((done) => {
    const timer = setInterval(() => {
      const now = performance.now() - t0;
      const md = navigator.mediaSession.metadata;
      if (site === null && md && md.title !== title0) site = now;
      if (audio === null && site !== null && !v.paused && v.readyState >= 3 && v.currentTime > 0 && v.currentTime < 3) audio = now;
      if (audio !== null || now > 12000) { clearInterval(timer); done(); }
    }, 20);
  });
  return { clickMs: Math.round(clickMs), siteMs: site === null ? null : Math.round(site), audioMs: audio === null ? null : Math.round(audio) };
}"""


def run(page, label, on):
    page.evaluate(f"document.documentElement.classList.toggle('{GLASS}', {str(on).lower()})")
    page.wait_for_timeout(1500)
    rows = []
    for _ in range(COUNT):
        rows.append(page.evaluate(PROBE))
        page.wait_for_timeout(1200)
    ok = [r for r in rows if r["audioMs"] is not None]
    print(label, json.dumps(rows))
    if ok:
        print(f"  медиана: щелчок {statistics.median(r['clickMs'] for r in ok)} мс, сайт {statistics.median(r['siteMs'] for r in ok)} мс, звук {statistics.median(r['audioMs'] for r in ok)} мс")


with sync_playwright() as p:
    browser = p.chromium.connect_over_cdp("http://127.0.0.1:9333", timeout=60000)
    page = next(pg for ctx in browser.contexts for pg in ctx.pages if "music.youtube.com" in pg.url)
    start = page.evaluate("(() => { const s = window.__ytmBar.state(); return { videoId: s.videoId, playlistId: s.playlistId, position: s.position, playing: s.playing, muted: s.muted, volume: s.volume }; })()")
    print("старт:", json.dumps(start))
    if start["playing"]:
        sys.exit("играет музыка: замер не запускаю")
    glass_was = page.evaluate(f"document.documentElement.classList.contains('{GLASS}')")
    page.evaluate("document.querySelector('#movie_player video').muted = true")
    page.evaluate("window.__ytmBar.playPause()")
    page.wait_for_timeout(1500)
    run(page, "стекло включено ", True)
    run(page, "стекло выключено", False)
    page.evaluate(f"document.documentElement.classList.toggle('{GLASS}', {str(glass_was).lower()})")
    page.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': start['videoId'], 'playlistId': start['playlistId'], 'position': start['position']})})")
    page.wait_for_timeout(4000)
    page.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false; })()")
    page.wait_for_timeout(800)
    print("конец:", json.dumps(page.evaluate("(() => { const s = window.__ytmBar.state(); return [s.title, s.playing, s.muted, s.volume]; })()"), ensure_ascii=False))
