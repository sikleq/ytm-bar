// Мост между приложением и страницей music.youtube.com.
// Подключается в каждый документ до загрузки страницы (AddScriptToExecuteOnDocumentCreated).
// Перед этим файлом подключается icons.js (константа YTM_BAR_ICONS).
// Как устроены места сайта, которые здесь используются, описано в docs/ARCHITECTURE.md.
(() => {
  'use strict';
  // Только сам YouTube Music: на страницах входа Google мосту делать нечего.
  if (window.top !== window || window.__ytmBar || location.hostname !== 'music.youtube.com') return;

  const RADIO_PREFIX = 'RDAMVM';
  const MIX_PARAMS = 'wAEB';
  const STATE_POLL_MS = 1000;
  const RESTORE_WAIT_MS = 30000;
  const RESTORE_SETTLE_MS = 1500;
  const RESTORE_QUEUE_WAIT_MS = 8000;
  const MIX_BUTTON_ID = 'ytm-bar-mix';
  const MINI_CLASS = 'ytm-bar-mini';
  const MINI_STYLE_ID = 'ytm-bar-mini-style';
  const MINI_CORNER_CLASS = 'ytm-bar-mini-corner';
  let miniOnTop = true;
  let miniOnTopButton = null;
  const SVG_NS = 'http://www.w3.org/2000/svg';

  const $ = (sel) => document.querySelector(sel);
  const player = () => $('#movie_player');
  const avToggle = () => $('ytmusic-av-toggle');
  const likeRenderer = () => $('ytmusic-player-bar ytmusic-like-button-renderer');
  const click = (el) => {
    if (!el) return false;
    el.click();
    return true;
  };
  const post = (msg) => window.chrome && window.chrome.webview && window.chrome.webview.postMessage(msg);

  // ---------- ошибки: каждая уходит в журнал приложения один раз ----------
  const reported = new Set();
  function report(where, err) {
    const message = `${where}: ${err && err.message ? err.message : err}`;
    if (reported.has(message)) return;
    reported.add(message);
    post({ type: 'error', message });
  }

  // ---------- настройки, которые присылает приложение ----------
  const prefs = { audioOnly: true };
  let audioEnforcedFor = '';
  let miniOn = false;

  // ---------- микс ----------
  // mix: { prevPlaylistId, baseline } пока включён наш микс; prevPlaylistId — очередь до микса.
  let mix = null;

  function currentVideoId() {
    const p = player();
    const data = p && p.getVideoData ? p.getVideoData() : null;
    return (data && data.video_id) || '';
  }

  function currentPlaylistId() {
    const p = player();
    return (p && p.getPlaylistId && p.getPlaylistId()) || '';
  }

  const automixToggle = () => $('#automix');
  const autoplayOn = () => {
    const t = automixToggle();
    return !!(t && t.getAttribute('aria-pressed') === 'true');
  };

  // Сайт сам продолжает любую песню похожими треками (очередь RDAMVM), пока включено
  // «Автовоспроизведение». Поэтому «микс включён» = наш микс или очередь RDAMVM при включённом автовоспроизведении.
  function mixActive() {
    const pl = currentPlaylistId();
    if (mix && pl && !pl.startsWith(RADIO_PREFIX) && pl !== mix.baseline) mix = null; // включили другую очередь
    return !!mix || (pl.startsWith(RADIO_PREFIX) && autoplayOn());
  }

  // ---------- громкость, повтор, фильтры микса ----------
  const playerBar = () => $('ytmusic-player-bar');
  const volumeSlider = () => $('#volume-slider');

  // Громкость ставится через ползунок сайта: у него своя шкала (60 на ползунке = 29% у плеера),
  // а API плеера setVolume ползунок не двигает, и сайт потом возвращает своё значение.
  function setVolume(value) {
    const slider = volumeSlider();
    if (!slider) return false;
    slider.value = Math.max(0, Math.min(100, Math.round(value)));
    slider.dispatchEvent(new Event('change', { bubbles: true }));
    const p = player();
    if (p && p.isMuted && p.isMuted() && slider.value > 0) click(playerBar().querySelector('.volume'));
    pushState();
    return true;
  }

  // Фильтры очереди микса («Все», «Популярное», «Редкие треки», настроения, годы). «Сохранить» — не фильтр.
  function mixChips() {
    return [...document.querySelectorAll('ytmusic-player-page ytmusic-chip-cloud-chip-renderer')]
      .filter((c) => c.getAttribute('chip-style') !== 'STYLE_TRANSPARENT' && c.textContent.trim());
  }

  function selectChip(index) {
    const chip = mixChips()[index];
    if (!chip) return false;
    return click(chip.querySelector('a, button, [role=button]') || chip);
  }

  // ---------- мгновенные «следующий/предыдущий» ----------
  // Сайт грузит следующую песню 0,5–1 с, и до этого отдаёт старое название. Поэтому сразу после клика
  // показываем песню из очереди, пока плеер не переключится (или не пройдёт PENDING_TRACK_MS).
  const PENDING_TRACK_MS = 4000;
  const PREVIOUS_RESTARTS_AFTER_S = 3; // после 3 секунд «назад» на сайте перематывает текущую песню в начало
  let pendingTrack = null;

  function queueNeighbour(offset, fromId) {
    const items = [...document.querySelectorAll('ytmusic-player-queue ytmusic-player-queue-item')];
    // Текущую песню ищем по id, потом по названию: отметка selected иногда остаётся сразу на двух элементах.
    const md = navigator.mediaSession && navigator.mediaSession.metadata;
    const title = (md && md.title) || '';
    const titleOf = (i) => { const el = i.querySelector('.song-title'); return el ? el.textContent.trim() : ''; };
    const selected = items.map((i, n) => (i.hasAttribute('selected') ? n : -1)).filter((n) => n >= 0);
    const byId = items.findIndex((i) => i.data && i.data.videoId === fromId);
    const index = byId >= 0 ? byId : selected.find((n) => titleOf(items[n]) === title)
      ?? items.findIndex((i) => titleOf(i) === title && title !== '');
    if (index < 0) return null;
    // В очереди песня часто идёт парой, трек и его клип с тем же названием, а сайт переключает на следующую песню.
    // Без этого пропуска виджет показывал то же название, пока не ответит сайт (замер 01.11.2026: новое название в
    // 1 случае из 5). «Песня (feat. X)» и «Песня» тоже пара, поэтому скобки не считаются.
    const base = (t) => t.replace(/\s*[([].*$/, '').trim().toLowerCase();
    // Название из плеера отстаёт от песни: на быстрых нажатиях это ещё прошлая песня, и пропускалась бы как раз она.
    const current = byId >= 0 ? [base(titleOf(items[index]))] : [base(title), base(titleOf(items[index]))];
    let n = index + offset;
    while (items[n] && current.includes(base(titleOf(items[n])))) n += offset;
    const item = items[n];
    if (!item) return null;
    const data = item.data || {};
    const thumbs = (data.thumbnail && data.thumbnail.thumbnails) || [];
    const text = (sel) => { const el = item.querySelector(sel); return el ? el.textContent.trim() : ''; };
    return {
      videoId: data.videoId || '',
      title: text('.song-title'),
      artist: text('.byline'),
      artwork: thumbs.length ? thumbs[thumbs.length - 1].url : '',
    };
  }

  // Пауза сразу после переключения: пока новая песня грузится, кнопка сайта ни на что не влияет, а загрузившись, песня
  // сама начинает играть (замер 01.11.2026: паузу снимало 8 раз из 8). Поэтому в эти секунды пауза запоминается как
  // намерение и применяется, когда сайт начнёт играть.
  const SWITCH_SETTLE_MS = 5000;
  let switchUntil = 0;
  let pauseAfterSwitch = false;

  function playPause() {
    const p = player();
    if (Date.now() >= switchUntil || !p || !p.pauseVideo || !p.playVideo) {
      pauseAfterSwitch = false;
      return click($('#play-pause-button'));
    }
    pauseAfterSwitch = !pauseAfterSwitch;
    if (pauseAfterSwitch) p.pauseVideo();
    else p.playVideo();
    pushState();
    return true;
  }

  function keepPauseAfterSwitch() {
    if (!pauseAfterSwitch) return;
    if (Date.now() >= switchUntil) {
      pauseAfterSwitch = false;
      return;
    }
    const p = player();
    if (p && p.pauseVideo) p.pauseVideo();
  }

  function skip(offset) {
    switchUntil = Date.now() + SWITCH_SETTLE_MS;
    pauseAfterSwitch = false;
    const p = player();
    const restartOnly = offset < 0 && p && p.getCurrentTime && p.getCurrentTime() > PREVIOUS_RESTARTS_AFTER_S;
    const playerId = currentVideoId();
    // Прошлое нажатие ещё не дошло до плеера: считаем от обещанной им песни.
    const fromId = pendingTrack && pendingTrack.from.includes(playerId) ? pendingTrack.videoId : playerId;
    const target = restartOnly ? null : queueNeighbour(offset, fromId);
    const button = $(offset > 0 ? 'ytmusic-player-bar .next-button' : 'ytmusic-player-bar .previous-button');
    // Название до щелчка: сам щелчок страница обрабатывает 0,3 с и дольше, и виджет ждал бы его (замер 01.11.2026).
    // Без id нельзя: новое название со старым id попало бы в историю как переключённая песня.
    if (button && target && target.title && target.videoId) {
      pendingTrack = { ...target, from: [playerId, settled ? settled.videoId : playerId], until: Date.now() + PENDING_TRACK_MS };
      pushState();
    }
    const ok = click(button);
    if (!ok && pendingTrack) {
      pendingTrack = null;
      pushState();
    }
    return ok;
  }

  function applyPending(s) {
    if (!pendingTrack) return s;
    const waiting = pendingTrack.from.includes(s.videoId);
    // Плеер уже на этой песне, но ещё не начал играть (или, если просили паузу, ещё не встал): обещание держится.
    const notStarted = s.videoId === pendingTrack.videoId && s.playing === pauseAfterSwitch;
    if (Date.now() > pendingTrack.until || (!waiting && !notStarted)) {
      pendingTrack = null;
      return s;
    }
    return { ...s, videoId: pendingTrack.videoId, title: pendingTrack.title, artist: pendingTrack.artist,
      artwork: pendingTrack.artwork || s.artwork, position: 0, playing: !pauseAfterSwitch, likeStatus: '' };
  }

  // Ctrl+Z на странице: отменить последний лайк/дизлайк. e.code, чтобы работало и в русской раскладке.
  // В полях ввода (поиск сайта) Ctrl+Z остаётся обычной отменой текста.
  document.addEventListener('keydown', (e) => {
    if (!(e.ctrlKey && !e.shiftKey && !e.altKey && e.code === 'KeyZ')) return;
    const t = e.target;
    if (t && (t.isContentEditable || /^(INPUT|TEXTAREA)$/.test(t.tagName))) return;
    e.preventDefault();
    post({ type: 'command', name: 'undo' });
  }, true);

  // ---------- состояние ----------
  function state() {
    return applyPending(settle(rawState()));
  }

  // При смене песни id плеера меняется сразу, а название и обложка приходят позже, бывает и пустые, и видео на это время стоит.
  // Виджет получал старое название с новым id и значок паузы (замер 01.11.2026: 0,1–0,5 с при быстрых нажатиях и обычном переходе).
  // Поэтому показываем прошлую песню целиком, пока не придут данные новой, а загрузка не считается паузой.
  const METADATA_WAIT_MS = 2000;
  const LOADING_NOT_PAUSE_MS = 4000;
  const LOADING_STATES = [-1, 3, 5];
  let settled = null;
  let change = null;

  function settle(raw) {
    if (settled && raw.videoId !== settled.videoId) {
      if (!change || change.to !== raw.videoId) change = { to: raw.videoId, at: Date.now(), wasPlaying: settled.playing };
      const stale = !raw.title || (raw.title === settled.title && raw.artwork === settled.artwork);
      if (stale && Date.now() - change.at < METADATA_WAIT_MS) {
        return { ...raw, videoId: settled.videoId, title: settled.title, artist: settled.artist, artwork: settled.artwork,
          position: settled.position, duration: settled.duration, likeStatus: settled.likeStatus, playing: settled.playing };
      }
    } else if (settled && !raw.title) {
      return { ...raw, title: settled.title, artist: settled.artist, artwork: settled.artwork };
    }
    const p = player();
    const loading = change && change.to === raw.videoId && change.wasPlaying && !raw.playing && !pauseAfterSwitch
      && Date.now() - change.at < LOADING_NOT_PAUSE_MS && p && p.getPlayerState && LOADING_STATES.includes(p.getPlayerState());
    const s = loading ? { ...raw, playing: true } : raw;
    settled = s;
    return s;
  }

  function rawState() {
    const p = player();
    const md = navigator.mediaSession && navigator.mediaSession.metadata;
    const data = p && p.getVideoData ? p.getVideoData() : null;
    const artwork = md && md.artwork && md.artwork.length ? md.artwork[md.artwork.length - 1].src : '';
    // На странице бывает несколько <video>: берём видео внутри основного плеера.
    // Его флаг меняется синхронно с событиями play/pause, статус плеера YouTube запаздывает.
    const video = p ? p.querySelector('video') : null;
    const playing = video ? !video.paused && !video.ended : !!(p && p.getPlayerState && p.getPlayerState() === 1);
    const toggle = avToggle();
    const like = likeRenderer();
    return {
      type: 'state',
      videoId: (data && data.video_id) || '',
      title: (md && md.title) || (data && data.title) || '',
      artist: (md && md.artist) || (data && data.author) || '',
      artwork,
      playing,
      // Пока восстановленная песня не перемотана, сообщаем секунду, куда она встанет: иначе 0:00 затирал
      // сохранённую позицию (аудит 31.10.2026).
      position: restoring && !restoring.seeked ? restoring.position
        : Math.floor(p && p.getCurrentTime ? p.getCurrentTime() : 0),
      duration: Math.floor(p && p.getDuration ? p.getDuration() : 0),
      playlistId: currentPlaylistId(),
      signedIn: !$('a[href*="ServiceLogin"]'),
      likeStatus: (like && like.getAttribute('like-status')) || '',
      hasVideo: !!(toggle && toggle.hasAttribute('selected-item-has-video')),
      videoMode: !!(toggle && toggle.getAttribute('is-video-playback-mode-selected') === 'true'),
      mixActive: mixActive(),
      autoplay: autoplayOn(),
      mini: miniOn,
      volume: (() => { const s = volumeSlider(); return s ? Math.round(Number(s.value) || 0) : 0; })(),
      muted: !!(p && p.isMuted && p.isMuted()),
      repeat: (playerBar() && playerBar().getAttribute('repeat-mode')) || 'NONE',
      chips: mixChips().map((c) => ({ text: c.textContent.trim(), selected: c.hasAttribute('is-selected') })),
    };
  }

  // ---------- переходы внутри сайта ----------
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
  // Без params сайт молча игнорирует микс по уже играющей песне.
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
    const pl = currentPlaylistId();
    const prev = pl && !pl.startsWith(RADIO_PREFIX) ? pl : (mix ? mix.prevPlaylistId : '');
    if (!navigateWatch(mixEndpoint(videoId))) return false;
    mix = { prevPlaylistId: prev, baseline: pl };
    if (!autoplayOn()) click(automixToggle()); // без автовоспроизведения микс кончится на первой очереди
    return true;
  }

  // Выключить микс: вернуть очередь, которая была до него (альбом, плейлист), а если её не было,
  // выключить автовоспроизведение, чтобы похожие треки больше не добавлялись.
  function mixOff() {
    const videoId = currentVideoId();
    const prev = mix ? mix.prevPlaylistId : '';
    mix = null;
    if (prev && videoId) return navigateWatch({ videoId, playlistId: prev, params: MIX_PARAMS });
    if (autoplayOn()) click(automixToggle());
    return true;
  }

  function toggleMix() {
    return mixActive() ? mixOff() : startRadio(currentVideoId());
  }

  // ---------- трек или клип ----------
  function setVideoMode(video) {
    const toggle = avToggle();
    if (!toggle) return false;
    const isVideo = toggle.getAttribute('is-video-playback-mode-selected') === 'true';
    if (isVideo === video) return true;
    if (!video && !toggle.hasAttribute('audio-only-playback-available')) return false;
    return click(toggle.querySelector(video ? '.video-button' : '.song-button'));
  }

  // По умолчанию включается «Трек», а не клип: один раз на каждую песню,
  // чтобы не спорить с пользователем, если он сам выбрал «Видео».
  function enforceAudio() {
    if (!prefs.audioOnly || miniOn) return;
    const videoId = currentVideoId();
    if (!videoId || videoId === audioEnforcedFor) return;
    const toggle = avToggle();
    if (!toggle) return;
    if (toggle.getAttribute('is-video-playback-mode-selected') === 'true' && toggle.hasAttribute('audio-only-playback-available')) {
      if (click(toggle.querySelector('.song-button'))) audioEnforcedFor = videoId;
    } else if (toggle.getAttribute('is-audio-playback-mode-selected') === 'true') {
      audioEnforcedFor = videoId;
    }
  }

  // ---------- мини-экран клипа ----------
  // Страница сохраняет полный размер (окно показывает только её угол), видео ставится в прямоугольник мини-экрана:
  // --ytm-bar-mini-w и -h задаёт окно. Страница плеера сайта задаёт систему координат (transform), поэтому она во весь размер.
  const MINI_CSS = `
    html.${MINI_CLASS}, html.${MINI_CLASS} body { overflow: hidden !important; }
    html.${MINI_CLASS} ytmusic-player-page {
      left: 0 !important; top: 0 !important; right: auto !important; bottom: auto !important;
      width: 100vw !important; height: 100vh !important; margin: 0 !important; padding: 0 !important;
      visibility: visible !important; z-index: 2147482000 !important;
    }
    html.${MINI_CLASS} ytmusic-player#player {
      position: fixed !important; left: 0 !important; top: 0 !important; right: auto !important; bottom: auto !important;
      width: var(--ytm-bar-mini-w, 100vw) !important; height: var(--ytm-bar-mini-h, 100vh) !important;
      max-width: none !important; max-height: none !important; margin: 0 !important;
      visibility: visible !important; z-index: 2147483000 !important; background: #000 !important;
    }
    html.${MINI_CLASS} #movie_player, html.${MINI_CLASS} #movie_player .html5-video-container {
      width: 100% !important; height: 100% !important;
    }
    html.${MINI_CLASS} #movie_player video {
      width: 100% !important; height: 100% !important; left: 0 !important; top: 0 !important; object-fit: contain !important;
    }
    html.${MINI_CLASS} ytmusic-player .top-row-buttons, html.${MINI_CLASS} ytmusic-player .song-media-controls,
    html.${MINI_CLASS} ytmusic-player-bar, html.${MINI_CLASS} ytmusic-nav-bar,
    html.${MINI_CLASS} ytmusic-player-page #side-panel, html.${MINI_CLASS} .ytp-chrome-top,
    html.${MINI_CLASS} .ytp-chrome-bottom, html.${MINI_CLASS} .ytp-gradient-top,
    html.${MINI_CLASS} .ytp-gradient-bottom { visibility: hidden !important; }
    /* Окно мини-экрана перетаскивается за любое место видео (WebView2 non-client region). */
    html.${MINI_CLASS} body, html.${MINI_CLASS} ytmusic-player#player { app-region: drag; -webkit-app-region: drag; cursor: move; }
    /* Верхние углы не перетаскивают: в зоне перетаскивания страница не видит мышь, а здесь кнопки
       появляются при наведении. Слева «вернуть на место» и «поверх экрана», справа «закрыть». */
    .${MINI_CORNER_CLASS} { display: none; }
    html.${MINI_CLASS} .${MINI_CORNER_CLASS} {
      display: flex; position: fixed; top: 0; width: 64px; height: 48px; z-index: 2147483647;
      align-items: flex-start; padding: 8px; box-sizing: border-box; app-region: no-drag; -webkit-app-region: no-drag;
    }
    html.${MINI_CLASS} .${MINI_CORNER_CLASS}.left { left: 0; width: 96px; gap: 4px; justify-content: flex-start; }
    html.${MINI_CLASS} .${MINI_CORNER_CLASS}.right { left: calc(var(--ytm-bar-mini-w, 100vw) - 64px); justify-content: flex-end; }
    .${MINI_CORNER_CLASS} button {
      width: 28px; height: 28px; border: 0; border-radius: 50%; cursor: pointer; display: flex;
      align-items: center; justify-content: center; background: rgba(0,0,0,0.6); color: #fff;
      opacity: 0; transform: scale(0.9); transition: opacity 140ms ease-out, transform 140ms ease-out;
    }
    .${MINI_CORNER_CLASS}:hover button { opacity: 1; transform: scale(1); }
    .${MINI_CORNER_CLASS} button:hover { background: rgba(0,0,0,0.8); transform: scale(1.08); }
    @media (prefers-reduced-motion: reduce) { .${MINI_CORNER_CLASS} button { transition: none; } }
  `;

  function iconSvg(name, size) {
    const svg = document.createElementNS(SVG_NS, 'svg');
    svg.setAttribute('viewBox', '0 -960 960 960');
    svg.setAttribute('width', String(size));
    svg.setAttribute('height', String(size));
    svg.setAttribute('aria-hidden', 'true');
    const path = document.createElementNS(SVG_NS, 'path');
    path.setAttribute('fill', 'currentColor');
    path.setAttribute('d', YTM_BAR_ICONS[name]);
    svg.appendChild(path);
    return svg;
  }

  function cornerZone(side) {
    const zone = document.createElement('div');
    zone.className = `${MINI_CORNER_CLASS} ${side}`;
    document.body.appendChild(zone);
    return zone;
  }

  function cornerButton(zone, icon, label, command) {
    // innerHTML запрещён политикой Trusted Types на YouTube, поэтому всё собирается из элементов.
    const btn = document.createElement('button');
    btn.type = 'button';
    btn.title = label;
    btn.setAttribute('aria-label', label);
    btn.appendChild(iconSvg(icon, 18));
    btn.addEventListener('click', (e) => { e.stopPropagation(); post({ type: 'command', name: command }); });
    zone.appendChild(btn);
    return btn;
  }

  function paintMiniOnTop() {
    if (!miniOnTopButton) return;
    const label = miniOnTop ? 'Поверх экрана: включено' : 'Поверх экрана: выключено';
    miniOnTopButton.title = label;
    miniOnTopButton.setAttribute('aria-label', label);
    miniOnTopButton.replaceChildren(iconSvg(miniOnTop ? 'KeepFilled' : 'Keep', 18));
  }

  function setMiniOnTop(on) {
    miniOnTop = !!on;
    paintMiniOnTop();
    return true;
  }

  function ensureMiniChrome() {
    if (document.getElementById(MINI_STYLE_ID)) return;
    const style = document.createElement('style');
    style.id = MINI_STYLE_ID;
    style.textContent = MINI_CSS;
    document.head.appendChild(style);
    const left = cornerZone('left');
    cornerButton(left, 'MoveDown', 'Вернуть на место над виджетом', 'resetMini');
    miniOnTopButton = cornerButton(left, 'KeepFilled', 'Поверх экрана', 'toggleMiniOnTop');
    paintMiniOnTop();
    cornerButton(cornerZone('right'), 'Close', 'Закрыть клип', 'exitMini');
  }

  // ---------- оформление сайта в окне приложения ----------
  // Длинные меню (у трека 16 пунктов) сайт рисует узким столбцом с прокруткой в обе стороны — делаем две колонки.
  // Кнопка «Закрыть страницу проигрывателя» (▼) прячется: страница закрывается крестиком и щелчком по плееру,
  // а мини-экран нажимает её скриптом, это работает и у скрытой. Полосы прокрутки тонкие и тёмные: у обычной
  // полосы страницы внизу справа торчала стрелка «▼». У самой страницы полосы нет вовсе (листается колесом):
  // она занимала 8 px справа, и плеер внизу до края окна не доставал. Запас сайта под его полосу (12 px) обнулён.
  const APP_STYLE_ID = 'ytm-bar-app-style';
  // Стеклянная тема в окне: размытая обложка песни на фоне страницы, панели сайта поверх неё полупрозрачные.
  // Размытие за верхней панелью и плеером только там, где под ними прокручивается страница: оно самое дорогое.
  const GLASS_CLASS = 'ytm-bar-glass';
  const GLASS_ROOT = `html.${GLASS_CLASS}:not(.${MINI_CLASS})`;
  const APP_CSS = `
    /* Фон только у html: у body он бы закрыл размытую обложку (тело страницы низкое, сверху была чёрная полоса). */
    ${GLASS_ROOT} { background: #0b0b0d !important; }
    ${GLASS_ROOT} body { background: transparent !important; }
    ${GLASS_ROOT} body::before {
      content: ''; position: fixed; inset: -120px; z-index: -1; pointer-events: none;
      background: var(--ytm-bar-cover, none) center / cover no-repeat;
      filter: blur(90px) saturate(1.8) contrast(1.25) brightness(0.4);
    }
    ${GLASS_ROOT} ytmusic-browse-response .background-gradient { background: rgba(0, 0, 0, 0.12) !important; }
    /* Картинка сайта с жёстким нижним краем: её прикрывал убранный выше градиент, без него на фоне была резкая полоса. */
    ${GLASS_ROOT} ytmusic-fullbleed-thumbnail-renderer { display: none !important; }
    ${GLASS_ROOT} #guide-wrapper, ${GLASS_ROOT} #mini-guide-background {
      background: transparent !important;
      border-right: 1px solid rgba(255, 255, 255, 0.1);
    }
    ${GLASS_ROOT} ytmusic-player-page { background: rgba(8, 10, 14, 0.2) !important; }
    /* Как прозрачный вариант Liquid Glass: то, что под панелью, остаётся узнаваемым. Сильное размытие выглядело туманом, поэтому
       оно слабое, заливки почти нет, край очерчен чёткой линией света. Лёгкое затемнение только ради читаемости текста. */
    ${GLASS_ROOT} #nav-bar-background {
      background: rgba(0, 0, 0, 0.08) !important;
      backdrop-filter: blur(10px) saturate(1.5);
      border-bottom: 1px solid rgba(255, 255, 255, 0.16);
    }
    ${GLASS_ROOT} #player-bar-background {
      background: rgba(0, 0, 0, 0.2) !important;
      backdrop-filter: blur(10px) saturate(1.5);
      border-top: 1px solid rgba(255, 255, 255, 0.32);
    }
    ${GLASS_ROOT} ytmusic-player-bar { background: transparent !important; }
    ytmusic-menu-popup-renderer:has(#items > :nth-child(9)) { overflow-x: hidden !important; max-height: none !important; }
    ytmusic-menu-popup-renderer #items:has(> :nth-child(9)) {
      display: grid !important; grid-template-columns: repeat(2, minmax(220px, 1fr)); width: 460px;
    }
    ytmusic-player-bar .toggle-player-page-button { display: none !important; }
    .ytm-bar-guide-item {
      display: flex; align-items: center; gap: 20px; width: 100%; height: 48px; padding: 0 16px; box-sizing: border-box;
      border: 0; border-radius: 8px; background: transparent; color: #fff; cursor: pointer; text-align: left;
      font: 500 16px Roboto, 'Segoe UI', sans-serif; transition: background 120ms ease-out;
    }
    .ytm-bar-guide-item:hover { background: rgba(255, 255, 255, 0.1); }
    ytmusic-app[guide-collapsed] .ytm-bar-guide-item, #mini-guide .ytm-bar-guide-item {
      flex-direction: column; justify-content: center; gap: 4px; height: 64px; padding: 0; font-size: 10px;
    }
    ytmusic-app-layout { --ytmusic-scrollbar-width: 0px !important; }
    * { scrollbar-width: auto !important; scrollbar-color: auto !important; }
    html { scrollbar-width: none !important; }
    ::-webkit-scrollbar { width: 8px; height: 8px; background: transparent; }
    ::-webkit-scrollbar-thumb { background: rgba(255,255,255,0.22); border-radius: 4px; }
    ::-webkit-scrollbar-thumb:hover { background: rgba(255,255,255,0.35); }
    ::-webkit-scrollbar-button, ::-webkit-scrollbar-corner { display: none; background: transparent; }
    .ytm-bar-nav-button {
      width: 40px; height: 40px; padding: 8px; margin: 0 4px; border: 0; border-radius: 50%;
      background: transparent; color: rgba(255,255,255,0.85); cursor: pointer;
      display: inline-flex; align-items: center; justify-content: center;
    }
    .ytm-bar-nav-button:hover { background: rgba(255,255,255,0.1); }
  `;

  // «Настройки» в левой панели сайта, под его пунктами: и в обычной панели, и в узкой (значок с подписью под ним).
  // Сайт перестраивает панель, поэтому проверяется вместе с остальным оформлением.
  function ensureGuideSettings() {
    document.querySelectorAll('ytmusic-guide-renderer').forEach((guide) => {
      const items = guide.querySelector('ytmusic-guide-section-renderer #items');
      if (!items || items.querySelector('.ytm-bar-guide-item')) return;
      const item = document.createElement('button');
      item.type = 'button';
      item.className = 'ytm-bar-guide-item';
      item.title = 'Настройки YTM Bar';
      item.appendChild(iconSvg('Tune', 24));
      const label = document.createElement('span');
      label.textContent = 'Настройки';
      item.appendChild(label);
      item.addEventListener('click', (e) => { e.stopPropagation(); post({ type: 'command', name: 'showSettings' }); });
      items.appendChild(item);
    });
  }

  // Кнопка приложения в верхней панели сайта: история действий.
  const NAV_BUTTONS = [
    { id: 'ytm-bar-history', icon: 'History', label: 'История действий YTM Bar', command: 'showHistory' },
  ];

  function ensureAppChrome() {
    if (!document.getElementById(APP_STYLE_ID)) {
      const style = document.createElement('style');
      style.id = APP_STYLE_ID;
      style.textContent = APP_CSS;
      document.head.appendChild(style);
    }
    const host = $('ytmusic-nav-bar .right-content') || $('ytmusic-nav-bar #right-content');
    if (!host) return;
    ensureGuideSettings();
    for (const b of [...NAV_BUTTONS].reverse()) {
      if (document.getElementById(b.id)) continue;
      const btn = document.createElement('button');
      btn.id = b.id;
      btn.type = 'button';
      btn.className = 'ytm-bar-nav-button';
      btn.title = b.label;
      btn.setAttribute('aria-label', b.label);
      btn.appendChild(iconSvg(b.icon, 24));
      btn.addEventListener('click', (e) => { e.stopPropagation(); post({ type: 'command', name: b.command }); });
      host.prepend(btn);
    }
  }

  // Ещё мини-экран закрывается кнопкой клипа в виджете и клавишей Esc.
  document.addEventListener('keydown', (e) => {
    if (miniOn && e.key === 'Escape') post({ type: 'command', name: 'exitMini' });
  }, true);

  // Страница плеера, закрытая на сайте, сдвинута вниз на высоту окна (transform), и видео вместе с ней.
  // Поэтому на время мини-экрана она открывается, а потом закрывается обратно.
  let pageOpenedForMini = false;
  const playerPageOpen = () => {
    const page = $('ytmusic-player-page');
    return !!(page && page.hasAttribute('player-page-open'));
  };
  const togglePlayerPage = () => click($('ytmusic-player-bar .toggle-player-page-button'));

  // Сайт ставит паузу при переключении «Трек» ↔ «Видео»: если музыка играла, включаем её обратно.
  function switchModeKeepingPlayback(video) {
    const wasPlaying = state().playing;
    setVideoMode(video);
    if (!wasPlaying) return;
    let tries = 0;
    const timer = setInterval(() => {
      tries += 1;
      const p = player();
      const v = p && p.querySelector('video');
      if (v && !v.paused) {
        clearInterval(timer);
      } else if (tries > 20) {
        clearInterval(timer);
        report('mini', 'воспроизведение не возобновилось после переключения трек/видео');
      } else if (v && v.readyState >= 2) {
        click($('#play-pause-button'));
      }
    }, 250);
  }

  function setMiniSize(width, height) {
    const root = document.documentElement.style;
    root.setProperty('--ytm-bar-mini-w', `${width}px`);
    root.setProperty('--ytm-bar-mini-h', `${height}px`);
    window.dispatchEvent(new Event('resize'));
    return true;
  }

  function setMini(on) {
    if (on === miniOn) return true;
    if (on) {
      ensureMiniChrome();
      if (!playerPageOpen()) pageOpenedForMini = togglePlayerPage();
      switchModeKeepingPlayback(true);
    }
    miniOn = on;
    document.documentElement.classList.toggle(MINI_CLASS, on);
    window.dispatchEvent(new Event('resize'));
    if (!on) {
      if (pageOpenedForMini && playerPageOpen()) togglePlayerPage();
      pageOpenedForMini = false;
      if (prefs.audioOnly) {
        audioEnforcedFor = currentVideoId();
        switchModeKeepingPlayback(false);
      }
    }
    pushState();
    return true;
  }

  // ---------- отметки и повтор для истории действий ----------
  // Отметка песни тем же запросом, что шлёт сам сайт при нажатии «Нравится», но без кнопки: так можно отметить
  // песню, которая уже не играет, и вернуть дизлайк без того, чтобы сайт переключил песню.
  // Авторизация как у сайта: заголовок SAPISIDHASH из cookie SAPISID этой же вкладки.
  const LIKE_PATHS = { LIKE: 'like/like', DISLIKE: 'like/dislike', INDIFFERENT: 'like/removelike' };

  function cookie(name) {
    const part = document.cookie.split('; ').find((c) => c.startsWith(name + '='));
    return part ? decodeURIComponent(part.slice(name.length + 1)) : '';
  }

  async function sha1Hex(text) {
    const digest = await crypto.subtle.digest('SHA-1', new TextEncoder().encode(text));
    return [...new Uint8Array(digest)].map((b) => b.toString(16).padStart(2, '0')).join('');
  }

  async function sendLike(videoId, status) {
    const cfg = window.ytcfg;
    const sapisid = cookie('SAPISID') || cookie('__Secure-3PAPISID');
    if (!cfg || !cfg.get || !sapisid) throw new Error('нет данных входа сайта');
    const ts = Math.floor(Date.now() / 1000);
    const hash = await sha1Hex(`${ts} ${sapisid} ${location.origin}`);
    const res = await fetch(`/youtubei/v1/${LIKE_PATHS[status]}?prettyPrint=false`, {
      method: 'POST',
      credentials: 'include',
      headers: {
        'Content-Type': 'application/json',
        Authorization: `SAPISIDHASH ${ts}_${hash}`,
        'X-Origin': location.origin,
        'X-Goog-AuthUser': String(cfg.get('SESSION_INDEX') || 0),
      },
      body: JSON.stringify({ context: cfg.get('INNERTUBE_CONTEXT'), target: { videoId } }),
    });
    if (!res.ok) throw new Error(`сайт ответил ${res.status}`);
  }

  // Ответ приходит позже: приложение узнаёт об ошибке из журнала, а не из результата вызова.
  function setLike(videoId, status) {
    if (!/^[A-Za-z0-9_-]{11}$/.test(videoId || '') || !LIKE_PATHS[status]) return false;
    sendLike(videoId, status)
      .then(() => {
        // Сайт не обновляет кнопки после такого запроса: у играющей песни ставим отметку на кнопку сами,
        // иначе виджет и окно показывали старую отметку (аудит 31.10.2026).
        const like = likeRenderer();
        if (like && currentVideoId() === videoId) like.setAttribute('like-status', status);
      })
      .catch((err) => report('setLike', err));
    return true;
  }

  // Снова включить переключённую песню в той же очереди.
  function playTrack(videoId, playlistId) {
    if (!/^[A-Za-z0-9_-]{11}$/.test(videoId || '')) return false;
    const endpoint = { videoId };
    if (playlistId) endpoint.playlistId = playlistId;
    return navigateWatch(endpoint);
  }

  // Смена отметки отправляется сразу: после дизлайка сайт за доли секунды переключает песню,
  // и ежесекундный опрос не успевал увидеть дизлайк.
  let watchedLike = null;
  const likeObserver = new MutationObserver(() => pushState());
  function watchLike() {
    const like = likeRenderer();
    if (!like || like === watchedLike) return;
    likeObserver.disconnect();
    likeObserver.observe(like, { attributes: true, attributeFilter: ['like-status'] });
    watchedLike = like;
  }

  // ---------- восстановление последнего трека (на паузе, с той же секунды) ----------
  let restoring = null;

  function restore(session) {
    if (!session || !session.videoId) return false;
    const started = Date.now();
    const begin = () => {
      const p = player();
      if (!$('ytmusic-app') || !p) {
        if (Date.now() - started < RESTORE_WAIT_MS) setTimeout(begin, 500);
        return;
      }
      restoring = { videoId: session.videoId, position: session.position || 0, wasMuted: p.isMuted && p.isMuted(), seeked: false };
      if (p.mute) p.mute(); // чтобы при старте Windows не прозвучал кусок трека
      setTimeout(finishRestore, RESTORE_WAIT_MS);
      openAfterSiteQueue(session, started);
    };
    begin();
    return true;
  }

  // Сайт сам поднимает прошлую очередь при открытии страницы. Команда, поданная раньше неё, добавлялась в ту же очередь: песен
  // становилось вдвое больше, а указатель сайта оставался на песне прошлого сеанса. Первое «следующая» уводило на случайную
  // песню и останавливало её (замер 01.11.2026). Поэтому сначала ждём его очередь, а нужная песня могла уже в ней стоять.
  function openAfterSiteQueue(session, started) {
    const queued = $('ytmusic-player-queue ytmusic-player-queue-item');
    if (!queued && Date.now() - started < RESTORE_QUEUE_WAIT_MS) {
      setTimeout(() => openAfterSiteQueue(session, started), 250);
      return;
    }
    const selected = $('ytmusic-player-queue ytmusic-player-queue-item[selected]');
    if (currentVideoId() === session.videoId && selected && selected.data && selected.data.videoId === session.videoId) {
      handleRestore();
      return;
    }
    const endpoint = { videoId: session.videoId };
    if (session.playlistId) endpoint.playlistId = session.playlistId;
    navigateWatch(endpoint);
  }

  function handleRestore() {
    const p = player();
    if (!restoring || !p || currentVideoId() !== restoring.videoId) return;
    p.pauseVideo();
    if (!restoring.seeked && restoring.position > 2) {
      p.seekTo(restoring.position, true);
      p.pauseVideo();
    }
    restoring.seeked = true;
    setTimeout(finishRestore, RESTORE_SETTLE_MS);
  }

  function finishRestore() {
    if (!restoring) return;
    const p = player();
    if (p) {
      p.pauseVideo();
      if (!restoring.wasMuted && p.unMute) p.unMute();
    }
    restoring = null;
    pushState();
  }

  // ---------- кнопка «Включить микс» в нижней панели сайта ----------
  function ensureMixButton() {
    if (document.getElementById(MIX_BUTTON_ID)) return;
    const host = $('ytmusic-player-bar .right-controls-buttons');
    if (!host) return;
    const btn = document.createElement('button');
    btn.id = MIX_BUTTON_ID;
    btn.type = 'button';
    btn.setAttribute('aria-label', 'Включить микс по этой песне');
    btn.title = 'Включить микс по этой песне';
    btn.appendChild(iconSvg('Sensors', 24));
    Object.assign(btn.style, {
      width: '40px', height: '40px', padding: '8px', margin: '0 4px',
      border: '0', borderRadius: '50%', background: 'transparent',
      color: 'rgba(255,255,255,0.7)', cursor: 'pointer', display: 'inline-flex',
      alignItems: 'center', justifyContent: 'center',
    });
    btn.addEventListener('mouseenter', () => { btn.style.background = 'rgba(255,255,255,0.1)'; });
    btn.addEventListener('mouseleave', () => { btn.style.background = 'transparent'; });
    btn.addEventListener('click', (e) => { e.stopPropagation(); toggleMix(); });
    host.prepend(btn);
  }

  function paintMixButton(active) {
    const btn = document.getElementById(MIX_BUTTON_ID);
    if (!btn) return;
    btn.style.color = active ? '#ff4e8c' : 'rgba(255,255,255,0.7)';
    const label = active ? 'Выключить микс' : 'Включить микс по этой песне';
    btn.setAttribute('aria-label', label);
    btn.title = label;
  }

  // ---------- отправка состояния ----------
  let last = '';
  // Обложка для фона стеклянной темы. Серой или ещё не загруженной нет: остаётся прежняя.
  let glassCover = '';
  function paintGlassCover(artwork) {
    if (!artwork || artwork === glassCover) return;
    glassCover = artwork;
    document.documentElement.style.setProperty('--ytm-bar-cover', `url("${artwork.replace(/["\\]/g, '')}")`);
  }

  function pushState() {
    try {
      const s = state();
      paintGlassCover(s.artwork);
      paintMixButton(s.mixActive);
      const key = JSON.stringify(s);
      if (key !== last) {
        last = key;
        post(s);
      }
    } catch (err) {
      report('state', err);
    }
  }

  // Пауза, воспроизведение, смена трека, громкость и «без звука» отправляются сразу по событиям видео,
  // опрос раз в секунду нужен для позиции и подстраховки.
  // События медиа не всплывают, поэтому слушаем на фазе перехвата.
  for (const name of ['play', 'playing', 'pause', 'ended', 'loadeddata', 'emptied', 'volumechange']) {
    document.addEventListener(name, (e) => {
      try {
        if (e.type === 'play' || e.type === 'playing') keepPauseAfterSwitch();
        handleRestore();
      } catch (err) {
        report('restore', err);
      }
      pushState();
    }, true);
  }

  setInterval(() => {
    for (const [where, fn] of [['mix-button', ensureMixButton], ['audio-only', enforceAudio], ['like-watch', watchLike], ['app-chrome', ensureAppChrome]]) {
      try {
        fn();
      } catch (err) {
        report(where, err);
      }
    }
    pushState();
  }, STATE_POLL_MS);

  window.__ytmBar = {
    state,
    playPause,
    next: () => skip(1),
    previous: () => skip(-1),
    like: () => { const r = likeRenderer(); return click(r && r.querySelectorAll('button')[0]); },
    dislike: () => { const r = likeRenderer(); return click(r && r.querySelectorAll('button')[1]); },
    seek: (seconds) => { const p = player(); if (!p || !p.seekTo) return false; p.seekTo(Math.max(0, seconds), true); pushState(); return true; },
    setVolume,
    toggleMute: () => { const ok = click(playerBar() && playerBar().querySelector('.volume')); pushState(); return ok; },
    shuffle: () => click(playerBar() && playerBar().querySelector('.shuffle')),
    cycleRepeat: () => click(playerBar() && playerBar().querySelector('.repeat')),
    selectChip,
    startRadio,
    toggleMix,
    setMini,
    setMiniOnTop,
    setMiniSize,
    restore,
    setLike,
    playTrack,
    setPrefs: (p) => {
      if (typeof p.audioOnly === 'boolean') { prefs.audioOnly = p.audioOnly; audioEnforcedFor = ''; }
      if (typeof p.glassPage === 'boolean') document.documentElement.classList.toggle(GLASS_CLASS, p.glassPage);
      return true;
    },
  };
})();
