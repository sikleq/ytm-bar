"""Быстро вперёд, назад, вперёд: что страница отправляет виджету и что видно на панели.

python skip_rapid.py [пауза между нажатиями, мс]  -> таблица в выводе, кадры в tools/dev/skip_rapid.png.
Прогон дважды: из паузы и из игры. Нужен порт 9333; не запускается поверх игры и когда играет музыка. Звук выключен, в конце
песня и пауза возвращаются.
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
GAP = int(sys.argv[1]) if len(sys.argv) > 1 else 300
ROW = (160, 1036, 540, 1076)
SECONDS = 4.5
u = ctypes.WinDLL("user32")
pid = w.DWORD()
u.GetWindowThreadProcessId(w.HWND(u.GetForegroundWindow()), ctypes.byref(pid))
name = subprocess.check_output(["powershell", "-NoProfile", "-Command", f"(Get-Process -Id {pid.value}).ProcessName"], text=True).strip()
if name.lower().startswith("dota"):
    sys.exit("идёт игра: панель не видна")

WATCH = """(() => {
  const wv = window.chrome.webview;
  window.__rapidLog = [];
  if (!window.__rapidOrig) {
    window.__rapidOrig = wv.postMessage.bind(wv);
    wv.postMessage = (m) => {
      if (m && m.type === 'state') {
        const key = [m.videoId, m.title, m.artwork, m.playing].join('~');
        if (key !== window.__rapidKey) {
          window.__rapidKey = key;
          const p = document.querySelector('#movie_player');
          window.__rapidLog.push({ t: Date.now(), id: m.videoId, title: m.title, playing: m.playing, playerId: p.getVideoData().video_id, playerState: p.getPlayerState() });
        }
      }
      return window.__rapidOrig(m);
    };
  }
})()"""
PRESS = """(gap) => {
  window.__rapidLog.push({ t: Date.now(), press: 'вперёд' });
  window.__ytmBar.next();
  setTimeout(() => {
    window.__rapidLog.push({ t: Date.now(), press: 'назад' });
    window.__ytmBar.previous();
    setTimeout(() => {
      window.__rapidLog.push({ t: Date.now(), press: 'вперёд' });
      window.__ytmBar.next();
    }, gap);
  }, gap);
}"""


def run(pg, label, sheets):
    pg.evaluate("window.__rapidLog.length = 0")
    start = time.time()
    pg.evaluate(f"({PRESS})({GAP})")
    shots = []
    while time.time() - start < SECONDS:
        shots.append((time.time() - start, ImageGrab.grab(ROW).convert("RGB")))
        time.sleep(0.02)
    print(f"--- {label}")
    for row in pg.evaluate("window.__rapidLog.slice()"):
        at = row["t"] / 1000 - start
        if "press" in row:
            print(f"{at:5.2f}  НАЖАТИЕ {row['press']}")
        else:
            print(f"{at:5.2f}  {'играет' if row['playing'] else 'СТОИТ '}  «{row['title']}» {row['id']}  плеер {row['playerId']} сост={row['playerState']}")
    kept = [shots[0]]
    for t, img in shots[1:]:
        # Только обложка и кнопки: название бежит, а цвет плывёт.
        changed = max(max(ImageStat.Stat(ImageChops.difference(kept[-1][1].crop(b), img.crop(b))).mean) for b in ((12, 6, 42, 36), (250, 6, 345, 36)))
        if changed > 6:
            kept.append((t, img))
    print("смены кадра:", [round(t, 2) for t, _ in kept])
    sheets.append((label, kept))


with sync_playwright() as pw:
    b = pw.chromium.connect_over_cdp("http://127.0.0.1:9333", timeout=60000)
    pg = next(x for c in b.contexts for x in c.pages if "music.youtube.com" in x.url)
    st = pg.evaluate("(() => { const s = window.__ytmBar.state(); return { videoId: s.videoId, playlistId: s.playlistId, position: s.position, playing: s.playing }; })()")
    if st["playing"]:
        sys.exit("играет музыка: не запускаю")
    pg.evaluate("document.querySelector('#movie_player video').muted = true")
    sheets = []
    try:
        pg.evaluate(WATCH)
        run(pg, "из паузы", sheets)
        pg.wait_for_timeout(1500)
        pg.evaluate("(() => { const s = window.__ytmBar.state(); if (!s.playing) window.__ytmBar.playPause(); })()")
        pg.wait_for_timeout(2500)
        run(pg, "из игры", sheets)
        pg.wait_for_timeout(1500)
        pg.evaluate("window.__rapidLog.length = 0")
        pg.evaluate("(() => { const p = document.querySelector('#movie_player'); p.seekTo(p.getDuration() - 1.5, true); })()")
        start = time.time()
        pg.wait_for_timeout(5000)
        print("--- сама перешла на следующую")
        for row in pg.evaluate("window.__rapidLog.slice()"):
            print(f"{row['t'] / 1000 - start:5.2f}  {'играет' if row['playing'] else 'СТОИТ '}  «{row['title']}» {row['id']}  плеер {row['playerId']} сост={row['playerState']}")
        height = sum(len(k) * 42 + 22 for _, k in sheets)
        sheet = Image.new("RGB", (ROW[2] - ROW[0] + 60, height), (40, 40, 44))
        draw = ImageDraw.Draw(sheet)
        y = 0
        for label, kept in sheets:
            draw.text((4, y + 4), label, fill=(255, 220, 120))
            y += 22
            for t, img in kept:
                draw.text((4, y + 14), f"{t:.2f}", fill=(220, 220, 220))
                sheet.paste(img, (56, y))
                y += 42
        sheet.save(HERE / "skip_rapid.png")
    finally:
        pg.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); })()")
        pg.wait_for_timeout(800)
        pg.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': st['videoId'], 'playlistId': st['playlistId'], 'position': st['position']})})")
        pg.wait_for_timeout(4000)
        pg.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false; })()")
        pg.wait_for_timeout(800)
        print("конец:", json.dumps(pg.evaluate("(() => { const s = window.__ytmBar.state(); return [s.title, s.playing, s.muted, s.volume]; })()"), ensure_ascii=False))
