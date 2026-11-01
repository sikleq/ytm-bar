"""Очередь сайта: сколько элементов, где отмечена текущая, где песня из плеера, что в хранилище сайта. Только чтение.

python queue_state.py  -> нужен порт 9333.
"""
import json

from playwright.sync_api import sync_playwright

JS = """(() => {
  const items = [...document.querySelectorAll('ytmusic-player-queue ytmusic-player-queue-item')];
  const p = document.querySelector('#movie_player');
  const d = p.getVideoData();
  const id = d.video_id;
  const title = (i) => { const el = i.querySelector('.song-title'); return el ? el.textContent.trim() : '?'; };
  const app = document.querySelector('ytmusic-app');
  const hosts = ['ytmusic-player-queue', 'ytmusic-app', 'ytmusic-player-bar', 'ytmusic-player-page'];
  let store = null, host = '';
  for (const h of hosts) { const e = document.querySelector(h); if (e && e.store && e.store.getState) { store = e.store; host = h; break; } }
  const st = store ? store.getState() : null;
  const q = st && st.queue;
  const brief = {};
  if (q) for (const k of Object.keys(q)) {
    const v = q[k];
    brief[k] = Array.isArray(v) ? 'массив ' + v.length : (typeof v === 'object' ? (v ? 'объект' : null) : v);
  }
  return {
    current: id, currentTitle: d.title, playlist: new URLSearchParams(location.search).get('list'), url: location.pathname + location.search,
    total: items.length,
    occurrences: items.map((i, n) => (i.data && i.data.videoId === id ? n : -1)).filter((n) => n >= 0),
    selected: items.map((i, n) => (i.hasAttribute('selected') ? n + ' ' + title(i) : null)).filter(Boolean),
    host, queue: brief,
    actions: st ? Object.keys(st) : [],
  };
})()"""

with sync_playwright() as pw:
    b = pw.chromium.connect_over_cdp("http://127.0.0.1:9333", timeout=30000)
    pg = next(x for c in b.contexts for x in c.pages if "music.youtube.com" in x.url)
    print(json.dumps(pg.evaluate(JS), ensure_ascii=False, indent=1))
