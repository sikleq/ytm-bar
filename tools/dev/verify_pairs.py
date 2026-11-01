"""Проверка: пары «песня и клип» и полное название. Переключает от песни с клипом вперёд и назад, включает песню с «feat.».

python verify_pairs.py <id песни с клипом> <id песни с feat>  -> нужен порт 9333; поверх игры и когда играет музыка не запускается.
Звук выключен, в конце песня и пауза возвращаются. Лайки не трогает.
"""
import ctypes
import json
import subprocess
import sys
from ctypes import wintypes as w
from pathlib import Path

from playwright.sync_api import sync_playwright

PAIR, FEAT = sys.argv[1], sys.argv[2]
HERE = Path(__file__).parent
u = ctypes.WinDLL("user32")
pid = w.DWORD()
u.GetWindowThreadProcessId(w.HWND(u.GetForegroundWindow()), ctypes.byref(pid))
name = subprocess.check_output(["powershell", "-NoProfile", "-Command", f"(Get-Process -Id {pid.value}).ProcessName"], text=True).strip()
if name.lower().startswith("dota"):
    sys.exit("идёт игра")

WATCH = """(() => {
  const wv = window.chrome.webview;
  window.__pairLog = [];
  if (!window.__pairOrig) {
    window.__pairOrig = wv.postMessage.bind(wv);
    wv.postMessage = (m) => {
      if (m && m.type === 'state') {
        const key = [m.videoId, m.title, m.artwork, m.playing].join('~');
        if (key !== window.__pairKey) { window.__pairKey = key; window.__pairLog.push([m.videoId, m.title, m.artist, m.playing]); }
      }
      return window.__pairOrig(m);
    };
  }
})()"""


def open_song(pg, video_id, playlist):
    pg.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': video_id, 'playlistId': playlist, 'position': 0})})")
    pg.wait_for_timeout(3500)


def press(pg, what):
    pg.evaluate("window.__pairLog.length = 0")
    pg.evaluate(f"setTimeout(() => window.__ytmBar.{what}(), 20)")
    pg.wait_for_timeout(3000)
    print(what, json.dumps(pg.evaluate("window.__pairLog"), ensure_ascii=False))


with sync_playwright() as pw:
    b = pw.chromium.connect_over_cdp("http://127.0.0.1:9333", timeout=60000)
    pg = next(x for c in b.contexts for x in c.pages if "music.youtube.com" in x.url)
    st = pg.evaluate("(() => { const s = window.__ytmBar.state(); return { videoId: s.videoId, playlistId: s.playlistId, position: s.position, playing: s.playing }; })()")
    if st["playing"]:
        sys.exit("играет музыка: не запускаю")
    pg.evaluate("document.querySelector('#movie_player video').muted = true")
    try:
        pg.evaluate(WATCH)
        open_song(pg, PAIR, st["playlistId"])
        press(pg, "next")
        press(pg, "previous")
        press(pg, "previous")
        press(pg, "next")
        open_song(pg, FEAT, st["playlistId"])
        pg.wait_for_timeout(2500)
        print("feat:", json.dumps(pg.evaluate("[window.__ytmBar.state().title, window.__ytmBar.state().artist, document.querySelector('ytmusic-player-bar .title').textContent]"), ensure_ascii=False))
        pg.evaluate("document.querySelector('#movie_player').playVideo()")
        pg.wait_for_timeout(4000)
        print(subprocess.run([sys.executable, str(HERE / "marquee_pace.py"), "8"], capture_output=True, text=True, encoding="utf-8").stdout)
    finally:
        pg.evaluate(f"window.__ytmBar.restore({json.dumps({'videoId': st['videoId'], 'playlistId': st['playlistId'], 'position': st['position']})})")
        pg.wait_for_timeout(4000)
        pg.evaluate("(() => { const s = window.__ytmBar.state(); document.querySelector('#movie_player').pauseVideo(); document.querySelector('#movie_player video').muted = false; })()")
        pg.wait_for_timeout(800)
        print("конец:", json.dumps(pg.evaluate("(() => { const s = window.__ytmBar.state(); return [s.title, s.playing, s.muted, s.volume]; })()"), ensure_ascii=False))
