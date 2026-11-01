"""Что показывает виджет при переключении: все смены состояния страницы (название, id, обложка) и кадры панели с временем.

python skip_trace.py [сколько переключений]  -> таблица в выводе, кадры в tools/dev/skip_trace.png.
Нужен порт 9333; не запускается поверх игры и когда играет музыка. Звук выключен, в конце песня и пауза возвращаются.
"""
import ctypes
import json
import subprocess
import sys
import time
from ctypes import wintypes as w
from pathlib import Path

from PIL import Image, ImageChops, ImageDraw, ImageGrab, ImageStat
from playwright.sync_api import sync_playwright

HERE = Path(__file__).parent
COUNT = int(sys.argv[1]) if len(sys.argv) > 1 else 6
ROW = (160, 1036, 540, 1076)
u = ctypes.WinDLL("user32")
pid = w.DWORD()
u.GetWindowThreadProcessId(w.HWND(u.GetForegroundWindow()), ctypes.byref(pid))
name = subprocess.check_output(["powershell", "-NoProfile", "-Command", f"(Get-Process -Id {pid.value}).ProcessName"], text=True).strip()
if name.lower().startswith("dota"):
    sys.exit("идёт игра: панель не видна")

WATCH = """(() => {
  const short = (u) => (u || '').replace(/^https:[/][/]/, '').slice(-22);
  window.__skipLog = [];
  let last = '';
  // Сообщения виджету: первое «обещанное» название уходит до щелчка, таймер его не застаёт.
  const wv = window.chrome.webview;
  if (!window.__skipOrig) {
    window.__skipOrig = wv.postMessage.bind(wv);
    wv.postMessage = (m) => {
      if (m && m.type === 'state') {
        const key = [m.videoId, m.title, m.artwork, m.playing].join('~');
        if (key !== window.__skipPost) {
          window.__skipPost = key;
          window.__skipLog.push({ t: Date.now(), posted: true, id: m.videoId, title: m.title, artist: m.artist, art: short(m.artwork), playing: m.playing });
        }
      }
      return window.__skipOrig(m);
    };
  }
  window.__skipWatch = setInterval(() => {
    const s = window.__ytmBar.state();
    const p = document.querySelector('#movie_player');
    const d = p && p.getVideoData ? p.getVideoData() : {};
    const md = navigator.mediaSession.metadata;
    const row = { id: s.videoId, title: s.title, artist: s.artist, art: short(s.artwork), playing: s.playing,
      playerId: d.video_id, playerState: p && p.getPlayerState ? p.getPlayerState() : null,
      mdTitle: md && md.title, mdArt: md && md.artwork.length ? short(md.artwork[md.artwork.length - 1].src) : '' };
    const key = JSON.stringify(row);
    if (key !== last) { last = key; window.__skipLog.push({ t: Date.now(), ...row }); }
  }, 15);
})()"""


QUEUE = """(() => {
  const items = [...document.querySelectorAll('ytmusic-player-queue ytmusic-player-queue-item')];
  const id = document.querySelector('#movie_player').getVideoData().video_id;
  const at = items.findIndex((i) => i.data && i.data.videoId === id);
  const rows = [];
  for (let n = Math.max(0, at - 1); n < Math.min(items.length, at + 5); n++) {
    const i = items[n];
    const el = i.querySelector('.song-title');
    rows.push((n === at ? '>' : ' ') + (i.hasAttribute('selected') ? '*' : ' ') + ' ' + (i.data && i.data.videoId) + ' ' + (el ? el.textContent.trim() : '?'));
  }
  return { total: items.length, at, rows };
})()"""


def grab():
    return ImageGrab.grab(ROW).convert("RGB")


with sync_playwright() as pw:
    b = pw.chromium.connect_over_cdp("http://127.0.0.1:9333", timeout=60000)
    pg = next(x for c in b.contexts for x in c.pages if "music.youtube.com" in x.url)
    st = pg.evaluate("(() => { const s = window.__ytmBar.state(); return { videoId: s.videoId, playlistId: s.playlistId, position: s.position, playing: s.playing }; })()")
    if st["playing"]:
        sys.exit("играет музыка: не запускаю")
    pg.evaluate("document.querySelector('#movie_player video').muted = true; window.__ytmBar.playPause()")
    sheets = []
    try:
        pg.wait_for_timeout(2500)
        pg.evaluate(WATCH)
        for i in range(COUNT):
            pg.evaluate("window.__skipLog.length = 0")
            q = pg.evaluate(QUEUE)
            print(f"--- переключение {i + 1}: очередь {q['total']}, текущая {q['at']}")
            for line in q["rows"]:
                print("   ", line)
            start = time.time()
            pg.evaluate("setTimeout(() => window.__ytmBar.next(), 30)")
            shots = []
            while time.time() - start < 3.2:
                shots.append((time.time() - start, grab()))
                time.sleep(0.02)
            log = pg.evaluate("window.__skipLog.slice()")
            for row in log:
                at = row["t"] / 1000 - start
                what = "ВИДЖЕТУ" if row.get("posted") else f"игрок={row['playerId']} сост={row['playerState']} md=«{row['mdTitle']}» {row['mdArt']}"
                print(f"{at:5.2f}  {row['id']}  «{row['title']}»  обл={row['art'][:10]}  {'играет' if row['playing'] else 'стоит'}  {what}")
            kept = [shots[0]]
            for t, img in shots[1:]:
                if max(ImageStat.Stat(ImageChops.difference(kept[-1][1], img).crop((0, 0, 240, 40))).mean) > 3:
                    kept.append((t, img))
            print("смены кадра:", [round(t, 2) for t, _ in kept])
            sheets.append(kept)
            pg.wait_for_timeout(2500)
        width = ROW[2] - ROW[0] + 60
        height = sum(len(k) for k in sheets) * 42 + 8 * len(sheets)
        sheet = Image.new("RGB", (width, height), (40, 40, 44))
        draw = ImageDraw.Draw(sheet)
        y = 0
        for kept in sheets:
            for t, img in kept:
                draw.text((4, y + 14), f"{t:.2f}", fill=(220, 220, 220))
                sheet.paste(img, (56, y))
                y += 42
            y += 8
        sheet.save(HERE / "skip_trace.png")
    finally:
        pg.evaluate("clearInterval(window.__skipWatch)")
        pg.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); })()")
        pg.wait_for_timeout(800)
        pg.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': st['videoId'], 'playlistId': st['playlistId'], 'position': st['position']})})")
        pg.wait_for_timeout(4000)
        pg.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false; })()")
        pg.wait_for_timeout(800)
        print("конец:", json.dumps(pg.evaluate("(() => { const s = window.__ytmBar.state(); return [s.title, s.playing, s.muted, s.volume]; })()"), ensure_ascii=False))
