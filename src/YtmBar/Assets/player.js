// Мост между приложением и страницей music.youtube.com.
// Подключается в каждый документ до загрузки страницы (AddScriptToExecuteOnDocumentCreated).
// Перед этим файлом подключается icons.js (константа YTM_BAR_ICONS).
(() => {
  'use strict';
  if (window.top !== window || window.__ytmBar) return;

  const RADIO_PREFIX = 'RDAMVM';
  const MIX_PARAMS = 'wAEB';
  const STATE_POLL_MS = 1000;
  const MIX_BUTTON_ID = 'ytm-bar-mix';

  const $ = (sel) => document.querySelector(sel);
  const player = () => $('#movie_player');
  const click = (sel) => {
    const el = $(sel);
    if (!el) return false;
    el.click();
    return true;
  };

  function state() {
    const p = player();
    const md = navigator.mediaSession && navigator.mediaSession.metadata;
    const data = p && p.getVideoData ? p.getVideoData() : null;
    const artwork = md && md.artwork && md.artwork.length ? md.artwork[md.artwork.length - 1].src : '';
    // Флаг самого видео меняется синхронно с событиями play/pause, статус плеера YouTube запаздывает.
    // На странице бывает несколько <video>: берём видео внутри основного плеера.
    const video = p ? p.querySelector('video') : null;
    const playing = video ? !video.paused && !video.ended : !!(p && p.getPlayerState && p.getPlayerState() === 1);
    return {
      type: 'state',
      videoId: (data && data.video_id) || '',
      title: (md && md.title) || (data && data.title) || '',
      artist: (md && md.artist) || (data && data.author) || '',
      artwork,
      playing,
      position: Math.floor(p && p.getCurrentTime ? p.getCurrentTime() : 0),
      duration: Math.floor(p && p.getDuration ? p.getDuration() : 0),
      playlistId: (p && p.getPlaylistId && p.getPlaylistId()) || '',
      signedIn: !$('a[href*="ServiceLogin"]'),
    };
  }

  // Переход внутри приложения YouTube Music, без перезагрузки страницы.
  function navigateWatch(watchEndpoint) {
    const app = $('ytmusic-app');
    if (!app) return false;
    app.dispatchEvent(new CustomEvent('yt-navigate', {
      bubbles: true,
      composed: true,
      detail: { endpoint: { watchEndpoint } },
    }));
    return true;
  }

  // Пункт сайта «Включить микс» для песни: берём его из данных меню плеера,
  // а если меню ещё не загружено, собираем такой же (очередь RDAMVM<id>, params wAEB).
  // Без params сайт молча игнорирует повторный микс по уже играющей песне.
  function mixEndpoint(videoId) {
    const menus = document.querySelectorAll('ytmusic-player-page ytmusic-menu-renderer, ytmusic-player-bar ytmusic-menu-renderer');
    for (const menu of menus) {
      for (const item of (menu.data && menu.data.items) || []) {
        const r = item.menuNavigationItemRenderer;
        const w = r && r.navigationEndpoint && r.navigationEndpoint.watchEndpoint;
        if (w && w.videoId === videoId && typeof w.playlistId === 'string' && w.playlistId.startsWith(RADIO_PREFIX)) {
          return w;
        }
      }
    }
    return { videoId, playlistId: RADIO_PREFIX + videoId, params: MIX_PARAMS };
  }

  // Микс по песне. Если песня уже играет, она продолжается с того же места, меняется очередь.
  function startRadio(videoId) {
    if (!videoId) return false;
    return navigateWatch(mixEndpoint(videoId));
  }

  function startRadioForCurrent() {
    return startRadio(state().videoId);
  }

  // Кнопка «Микс по этой песне» в нижней панели плеера сайта.
  function ensureMixButton() {
    if (document.getElementById(MIX_BUTTON_ID)) return;
    const host = $('ytmusic-player-bar .right-controls-buttons');
    if (!host) return;
    const btn = document.createElement('button');
    btn.id = MIX_BUTTON_ID;
    btn.type = 'button';
    btn.title = 'Включить микс по этой песне';
    btn.setAttribute('aria-label', 'Включить микс по этой песне');
    // innerHTML запрещён политикой Trusted Types на YouTube, поэтому SVG собирается из элементов.
    const SVG_NS = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(SVG_NS, 'svg');
    svg.setAttribute('viewBox', '0 -960 960 960');
    svg.setAttribute('width', '24');
    svg.setAttribute('height', '24');
    svg.setAttribute('aria-hidden', 'true');
    const path = document.createElementNS(SVG_NS, 'path');
    path.setAttribute('fill', 'currentColor');
    path.setAttribute('d', YTM_BAR_ICONS.Sensors);
    svg.appendChild(path);
    btn.appendChild(svg);
    Object.assign(btn.style, {
      width: '40px', height: '40px', padding: '8px', margin: '0 4px',
      border: '0', borderRadius: '50%', background: 'transparent',
      color: 'rgba(255,255,255,0.7)', cursor: 'pointer', display: 'inline-flex',
      alignItems: 'center', justifyContent: 'center',
    });
    btn.addEventListener('mouseenter', () => { btn.style.color = '#fff'; btn.style.background = 'rgba(255,255,255,0.1)'; });
    btn.addEventListener('mouseleave', () => { btn.style.color = 'rgba(255,255,255,0.7)'; btn.style.background = 'transparent'; });
    btn.addEventListener('click', (e) => { e.stopPropagation(); startRadioForCurrent(); });
    host.prepend(btn);
  }

  window.__ytmBar = {
    state,
    playPause: () => click('#play-pause-button'),
    next: () => click('ytmusic-player-bar .next-button'),
    previous: () => click('ytmusic-player-bar .previous-button'),
    startRadio,
    startRadioForCurrent,
  };

  const post = (msg) => window.chrome && window.chrome.webview && window.chrome.webview.postMessage(msg);

  // Каждая ошибка уходит в журнал приложения один раз, чтобы сбой не проходил молча.
  const reported = new Set();
  function report(where, err) {
    const message = `${where}: ${err && err.message ? err.message : err}`;
    if (reported.has(message)) return;
    reported.add(message);
    post({ type: 'error', message });
  }

  let last = '';
  function pushState() {
    try {
      const s = state();
      const key = JSON.stringify(s);
      if (key !== last) {
        last = key;
        post(s);
      }
    } catch (err) {
      report('state', err);
    }
  }

  // Пауза, воспроизведение и смена трека отправляются сразу по событиям видео,
  // опрос раз в секунду нужен только для позиции и подстраховки.
  // События медиа не всплывают, поэтому слушаем на фазе перехвата.
  for (const name of ['play', 'playing', 'pause', 'ended', 'loadeddata', 'emptied']) {
    document.addEventListener(name, pushState, true);
  }

  setInterval(() => {
    try {
      ensureMixButton();
    } catch (err) {
      report('mix-button', err);
    }
    pushState();
  }, STATE_POLL_MS);
})();
