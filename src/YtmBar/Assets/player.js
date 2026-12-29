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
  const RESTORE_MIN_POSITION_S = 2;
  const RESTORE_SEEK_RETRIES = 3;
  const RESUME_CHECK_MS = 700;
  const RESTORE_QUEUE_WAIT_MS = 8000;
  const RESTORE_NAVIGATE_RETRY_MS = 5000;
  const RESTORE_NAVIGATE_RETRIES = 3;
  const MIX_BUTTON_ID = 'ytm-bar-mix';
  const MINI_CLASS = 'ytm-bar-mini';
  const MINI_STYLE_ID = 'ytm-bar-mini-style';
  const MINI_CORNER_CLASS = 'ytm-bar-mini-corner';
  let miniOnTop = true;
  let miniOnTopButton = null;
  const ACTIVE_COLOR = '#8b8cf8'; // включённая кнопка, как в окнах программы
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

  // Каждый отказ отдельно, а не один раз: приложение снимает с действия в истории пометку «отменено».
  const reportLikeFailed = (videoId, err) =>
    post({ type: 'likeFailed', videoId, message: String(err && err.message ? err.message : err) });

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
  function setVolume(value, keepMuted = false) {
    const slider = volumeSlider();
    if (!slider) return false;
    slider.value = Math.max(0, Math.min(100, Math.round(value)));
    slider.dispatchEvent(new Event('change', { bubbles: true }));
    const p = player();
    if (!keepMuted && p && p.isMuted && p.isMuted() && slider.value > 0) click(playerBar().querySelector('.volume'));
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

  // Строка очереди — одна песня. У многих внутри два варианта: песня и её клип, у каждого своё название и обложка. Сайт идёт
  // по строкам, а не по вариантам: у «Freeze» следующим элементом был её же клип «Jimmy Sax - Freeze (Official Video)», и виджет
  // показывал чужую обложку, пока сайт не ответит (просьба владельца 01.11.2026).
  const QUEUE_ITEM = 'ytmusic-player-queue ytmusic-player-queue-item';
  const QUEUE_PAIR = 'ytmusic-playlist-panel-video-wrapper-renderer';

  function queueRows() {
    const rows = [];
    for (const item of document.querySelectorAll(QUEUE_ITEM)) {
      const row = item.closest(QUEUE_PAIR) || item;
      if (rows[rows.length - 1] !== row) rows.push(row);
    }
    return rows;
  }

  const rowItems = (row) => (row.matches(QUEUE_PAIR) ? [...row.querySelectorAll('ytmusic-player-queue-item')] : [row]);
  const isClipVariant = (item) => !!item.closest('#counterpart-renderer');

  function queueItemFacts(item) {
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

  function queueNeighbour(offset, fromId) {
    const rows = queueRows();
    const owns = (row) => rowItems(row).find((i) => i.data && i.data.videoId === fromId);
    let index = rows.findIndex(owns);
    if (index < 0) {
      // Песни с этим id в очереди нет. Отметка сайта иногда стоит сразу на двух строках: тогда лучше не обещать ничего.
      const marked = rows.filter((row) => rowItems(row).some((i) => i.hasAttribute('selected')));
      if (marked.length !== 1) return null;
      index = rows.indexOf(marked[0]);
    }
    const next = rows[index + offset];
    if (!next) return null;
    const current = owns(rows[index]);
    const items = rowItems(next);
    // Сайт остаётся в том же виде: играл клип — будет клип следующей песни, если он есть.
    const item = (current && isClipVariant(current) && items.find(isClipVariant)) || items[0];
    return queueItemFacts(item);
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

  // Только пауза (таймер сна): кнопка-переключатель включила бы музыку, если та уже стоит.
  function pause() {
    const p = player();
    if (!p || !p.pauseVideo) return false;
    switchUntil = Date.now() + SWITCH_SETTLE_MS;
    pauseAfterSwitch = true;
    p.pauseVideo();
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

  // Человек сам нажал «играть» или выбрал песню на сайте: удержание паузы ему не мешает, иначе музыка в первые 5 с после таймера сна
  // сразу снова вставала на паузу. Остальные кнопки (очередь, текст, громкость) паузу не снимают. Слушаем на window: это раньше обработчика отметок на document, который может снова попросить паузу.
  // Нажатия виджета (click() из скрипта) не isTrusted и сюда не попадают.
  const PLAY_TARGETS = '#play-pause-button, #movie_player, ytmusic-play-button-renderer, ytmusic-player-queue-item, '
    + 'ytmusic-responsive-list-item-renderer, ytmusic-two-row-item-renderer, a[href*="watch?"]';
  const releasePause = (e) => {
    const t = e.target;
    if (!e.isTrusted || !t || !t.closest) return;
    const typing = t.isContentEditable || /^(INPUT|TEXTAREA)$/.test(t.tagName);
    const plays = e.type === 'click' || e.code === 'Enter' ? !!t.closest(PLAY_TARGETS) : e.code === 'Space' && !typing;
    if (plays) pauseAfterSwitch = false;
  };
  window.addEventListener('click', releasePause, true);
  window.addEventListener('keydown', releasePause, true);

  function holdPauseThroughSwitch() {
    switchUntil = Date.now() + SWITCH_SETTLE_MS;
    pauseAfterSwitch = true;
  }

  function skip(offset, keepPause = false) {
    switchUntil = Date.now() + SWITCH_SETTLE_MS;
    pauseAfterSwitch = keepPause;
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
    const s = settleLike(applyPending(settle(rawState())));
    const titleLate = !!lateTitle && s.videoId === lateTitle.videoId && s.title === lateTitle.title && s.artwork === lateTitle.artwork;
    return { ...s, pairVideoId: pairOf(s.videoId), titleLate };
  }

  // Второй вариант той же песни из её строки очереди: у трека это клип, у клипа трек. Названия у них бывают разные.
  function pairOf(videoId) {
    if (!videoId) return '';
    for (const row of queueRows()) {
      const ids = rowItems(row).map((i) => (i.data && i.data.videoId) || '');
      if (ids.includes(videoId)) return ids.find((id) => id && id !== videoId) || '';
    }
    return '';
  }

  // Кнопка отметки одна на все песни: после смены песни на ней ещё 1,5 с отметка прошлой (замер 02.11.2026). Дизлайк сайт ставит
  // в тот же миг, когда переключает песню, поэтому он выглядел отметкой новой песни, а её исчезновение снятием отметки. Отмена
  // такого «снятия» ставила дизлайк новой песне. Пока кнопка не сменилась после смены песни, отметка не подтверждена.
  const LIKE_SETTLE_MS = 4000;
  const DISLIKE_CLICK_MS = 5000;
  let likeSong = null;
  let likeAtSwitch = null;
  let likeSwitchAt = 0;
  // Отметка, которую кнопка сайта ещё не показывает: дизлайк в момент нажатия, новая отметка при возврате к песне.
  let likeClaim = null;

  function settleLike(s) {
    const like = likeRenderer();
    const attr = (like && like.getAttribute('like-status')) || '';
    if (s.videoId !== likeSong) {
      likeSong = s.videoId;
      likeAtSwitch = attr;
      likeSwitchAt = Date.now();
    } else if (likeAtSwitch !== null && (attr !== likeAtSwitch || Date.now() - likeSwitchAt >= LIKE_SETTLE_MS)) {
      likeAtSwitch = null;
    }
    if (likeClaim && Date.now() >= likeClaim.until) likeClaim = null;
    if (likeClaim && s.videoId === likeClaim.videoId) return { ...s, likeStatus: likeClaim.status, likeSettled: true };
    const likeSettled = likeAtSwitch === null;
    // Отметка осталась у прошлой песни: у новой её не показываем.
    if (!likeSettled && likeClaim) return { ...s, likeStatus: '', likeSettled };
    return { ...s, likeSettled };
  }

  // При смене песни id плеера меняется сразу, а название и обложка приходят позже, бывает и пустые, и видео на это время стоит.
  // Виджет получал старое название с новым id и значок паузы (замер 01.11.2026: 0,1–0,5 с при быстрых нажатиях и обычном переходе).
  // Поэтому показываем прошлую песню целиком, пока не придут данные новой, а загрузка не считается паузой.
  const METADATA_WAIT_MS = 2000;
  const LOADING_NOT_PAUSE_MS = 4000;
  const LOADING_STATES = [-1, 3, 5];
  let settled = null;
  let change = null;
  // Номер уже новой песни, а название за METADATA_WAIT_MS так и не пришло: приложение не должно принять её за прошлую.
  let lateTitle = null;

  function settle(raw) {
    if (settled && raw.videoId !== settled.videoId) {
      if (!change || change.to !== raw.videoId) change = { to: raw.videoId, at: Date.now(), wasPlaying: settled.playing };
      const stale = !raw.title || (raw.title === settled.title && raw.artwork === settled.artwork);
      if (stale && Date.now() - change.at < METADATA_WAIT_MS) {
        return { ...raw, videoId: settled.videoId, title: settled.title, artist: settled.artist, artwork: settled.artwork,
          position: settled.position, duration: settled.duration, likeStatus: settled.likeStatus, playing: settled.playing };
      }
      lateTitle = stale ? { videoId: raw.videoId, title: raw.title, artwork: raw.artwork } : null;
    } else if (settled && !raw.title) {
      return { ...raw, title: settled.title, artist: settled.artist, artwork: settled.artwork };
    }
    const p = player();
    // Восстановление само ставит паузу: это не загрузка. Иначе песня считалась играющей, и «пауза» её включала.
    const loading = !restoring && change && change.to === raw.videoId && change.wasPlaying && !raw.playing && !pauseAfterSwitch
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
    const videoId = (data && data.video_id) || '';
    // В очереди название полное: «Песня (feat. X)», плеер отдаёт его без «feat.» (просьба владельца 01.11.2026). И приходит оно
    // оттуда сразу, а не с задержкой, как данные плеера.
    const queued = [...document.querySelectorAll(QUEUE_ITEM)].find((i) => i.data && i.data.videoId === videoId);
    const facts = queued ? queueItemFacts(queued) : {};
    // На странице бывает несколько <video>: берём видео внутри основного плеера.
    // Его флаг меняется синхронно с событиями play/pause, статус плеера YouTube запаздывает.
    const video = p ? p.querySelector('video') : null;
    const playing = video ? !video.paused && !video.ended : !!(p && p.getPlayerState && p.getPlayerState() === 1);
    const toggle = avToggle();
    const like = likeRenderer();
    return {
      type: 'state',
      videoId,
      title: facts.title || (md && md.title) || (data && data.title) || '',
      artist: facts.artist || (md && md.artist) || (data && data.author) || '',
      artwork: facts.artwork || artwork,
      playing,
      // Пока восстановленная песня не перемотана, сообщаем секунду, куда она встанет: иначе 0:00 затирал
      // сохранённую позицию (аудит 31.10.2026).
      position: restoring && !restoring.seeked ? restoring.position
        : Math.floor(p && p.getCurrentTime ? p.getCurrentTime() : 0),
      duration: Math.floor(p && p.getDuration ? p.getDuration() : 0),
      playlistId: currentPlaylistId(),
      restoring: restoreRequested,
      likeStatus: (like && like.getAttribute('like-status')) || '',
      hasVideo: !!(toggle && toggle.hasAttribute('selected-item-has-video')),
      videoMode: !!(toggle && toggle.getAttribute('is-video-playback-mode-selected') === 'true'),
      mixActive: mixActive(),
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
    miniOnTopButton.style.color = miniOnTop ? ACTIVE_COLOR : '';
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
    cornerButton(left, 'MoveDown', 'Вернуть на место', 'resetMini');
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
  const LAVA_CLASS = 'ytm-bar-lava';
  const LAVA_ID = 'ytm-bar-lava-canvas';
  const GLASS_ROOT = `html.${GLASS_CLASS}:not(.${MINI_CLASS})`;
  // В мини-экране панели нет: там действуют правила сайта и мини-экрана.
  const BAR = `html:not(.${MINI_CLASS}) ytmusic-player-bar`;
  const BAR_HEIGHT = 88;
  const APP_CSS = `
    /* Логотип канала и карточки поверх клипа. */
    .iv-branding, .ytp-ce-element, .ytp-cards-teaser { display: none !important; }
    /* Фон только у html: у body он бы закрыл размытую обложку (тело страницы низкое, сверху была чёрная полоса). */
    ${GLASS_ROOT} { background: #0b0b0d !important; }
    ${GLASS_ROOT} body { background: transparent !important; }
    ${GLASS_ROOT} body::before {
      content: ''; position: fixed; inset: -120px; z-index: -1; pointer-events: none;
      background: var(--ytm-bar-cover, none) center / cover no-repeat;
      filter: blur(90px) saturate(1.8) contrast(1.25) brightness(0.4);
    }
    /* Лава как под стеклом виджета: маленький кадр программы растянут на окно; размытие мягкое, капли остаются каплями.
       Холст, а не картинка фона: на нём кадры перетекают один в другой (12 кадров в секунду сменой картинки шли рывками). */
    #${LAVA_ID} { display: none; }
    ${GLASS_ROOT}.${LAVA_CLASS} body::before { display: none; }
    ${GLASS_ROOT}.${LAVA_CLASS} #${LAVA_ID} {
      display: block; position: fixed; left: -12px; top: -12px; z-index: -1; pointer-events: none;
      width: calc(100% + 24px); height: calc(100% + 24px); object-fit: cover;
      filter: blur(5px) saturate(1.1);
      opacity: var(--ytm-bar-lava-opacity, 0.6);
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
    /* Панель плеера: слева песня, по центру управление и прогресс, справа режимы и звук. Сайтовые блоки разложены сеткой,
       кнопки «Случайно» и «Повтор» перенесены к остальному управлению (ensurePlayerBar). */
    html:not(.${MINI_CLASS}) ytmusic-app-layout { --ytmusic-player-bar-height: ${BAR_HEIGHT}px !important; }
    html:not(.${MINI_CLASS}) #player-bar-background { height: ${BAR_HEIGHT}px !important; }
    ${BAR} {
      height: ${BAR_HEIGHT}px !important; display: grid !important; box-sizing: border-box; padding: 0 16px; column-gap: 16px;
      grid-template-columns: minmax(200px, 1fr) minmax(340px, 480px) minmax(200px, 1fr);
      grid-template-rows: 54px 24px; align-content: center;
    }
    ${BAR} #left-controls { display: contents !important; }
    ${BAR} .left-controls-buttons {
      grid-column: 2 !important; grid-row: 1 !important; display: flex !important; align-items: center; justify-content: center;
      gap: 2px; width: auto !important; margin: 0 !important; padding: 0 !important;
    }
    /* Порядок кнопок слева и справа от «играть» задаёт расстановка из настроек (arrangePageButtons, свойство order). */
    ${BAR} #play-pause-button {
      width: 46px !important; height: 46px !important; padding: 8px !important; margin: 0 8px !important; border-radius: 50%;
      background: #fff !important; --iron-icon-fill-color: #000; transition: transform 120ms ease-out;
    }
    ${BAR} #play-pause-button:hover { transform: scale(1.06); }
    ${BAR} #play-pause-button yt-icon, ${BAR} #play-pause-button svg, ${BAR} #play-pause-button path { fill: #000 !important; color: #000 !important; }
    ${BAR} #play-pause-button yt-icon { width: 28px !important; height: 28px !important; }
    /* На каждое снятие с паузы сайт на ~260 мс объявляет загрузку, хотя всё скачано (замер 04.11.2026), и подменяет кнопку значком.
       Кнопка остаётся на месте; значок на ней мерцает, только если загрузка настоящая и дольше 600 мс. */
    ${BAR} #play-pause-button[hidden] { display: inline-block !important; }
    ${BAR} .spinner-container { display: none !important; }
    ${BAR} #play-pause-button[hidden] yt-icon { animation: ytm-bar-wait 900ms ease-in-out 600ms infinite; }
    @keyframes ytm-bar-wait { 50% { opacity: 0.25; } }
    /* В узком окне сайт прячет эти кнопки под стрелку. Здесь они остаются на месте, стрелка не нужна. */
    ${BAR} .left-controls-buttons .shuffle, ${BAR} .left-controls-buttons .repeat, ${BAR} .right-controls-buttons .volume { display: inline-flex !important; }
    ${BAR} .expand-button { display: none !important; }
    ${BAR} .time-info {
      grid-column: 2 !important; grid-row: 2 !important; justify-self: end; align-self: center; width: 92px; text-align: right;
      margin: 0 !important; padding: 0 !important; font: 500 12px Roboto, 'Segoe UI', sans-serif; font-variant-numeric: tabular-nums;
      color: rgba(255, 255, 255, 0.72) !important;
    }
    ${BAR} #progress-bar {
      grid-column: 2 !important; grid-row: 2 !important; align-self: center; position: relative !important;
      top: auto !important; left: auto !important; right: auto !important;
      width: calc(100% - 100px) !important; margin: 0 !important; height: 18px !important;
      --paper-slider-active-color: var(--ytm-bar-accent, #fff) !important;
      --paper-slider-knob-color: var(--ytm-bar-accent, #fff) !important;
      --paper-slider-container-color: rgba(255, 255, 255, 0.2) !important;
    }
    ${BAR} #progress-bar #sliderContainer { margin: 0 !important; width: 100% !important; }
    ${BAR} .middle-controls {
      grid-column: 1 !important; grid-row: 1 / span 2 !important; align-self: center; display: flex !important; align-items: center;
      justify-content: flex-start !important; width: auto !important; min-width: 0; padding: 0 !important; margin: 0 !important;
    }
    ${BAR} .thumbnail-image-wrapper { width: 56px !important; height: 56px !important; flex: none; margin: 0 12px 0 0 !important; border-radius: 8px; overflow: hidden; }
    ${BAR} .thumbnail-image-wrapper img { width: 56px !important; height: 56px !important; object-fit: cover; }
    ${BAR} .content-info-wrapper { flex: 1 1 0; min-width: 0; max-width: none !important; }
    ${BAR} .byline-wrapper { display: block !important; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    ${BAR} .middle-controls-buttons { flex: none; width: auto !important; margin-left: 8px !important; padding: 0 0 0 4px !important; border-left: 1px solid rgba(255, 255, 255, 0.14); }
    ${BAR} #right-controls {
      grid-column: 3 !important; grid-row: 1 / span 2 !important; align-self: center; justify-self: end; display: flex !important;
      flex-direction: row-reverse !important; align-items: center; width: auto !important; padding: 0 !important; margin: 0 !important;
    }
    ${BAR} .right-controls-buttons { display: flex !important; align-items: center; width: auto !important; margin: 0 !important; padding: 0 !important; }
    ${BAR} #volume-slider { width: 112px !important; display: block !important; opacity: 1 !important; margin: 0 !important; }
    ${BAR} #volume-slider #sliderContainer { margin: 0 12px !important; width: calc(100% - 24px) !important; }
    .ytm-bar-bar-button {
      width: 40px; height: 40px; padding: 8px; flex: none; border: 0; border-radius: 50%; background: transparent; cursor: pointer;
      color: rgba(255, 255, 255, 0.72); display: inline-flex; align-items: center; justify-content: center;
      transition: background 120ms ease-out, color 120ms ease-out;
    }
    .ytm-bar-bar-button:hover { background: rgba(255, 255, 255, 0.1); color: #fff; }
    /* Иконка подрастает при наведении, как у кнопок виджета и плеера (IconButton в Controls.xaml) */
    .ytm-bar-bar-button svg, .ytm-bar-nav-button svg { transition: transform 120ms ease-out; }
    .ytm-bar-bar-button:hover:not(:disabled) svg, .ytm-bar-nav-button:hover svg { transform: scale(1.12); }
    .ytm-bar-bar-button:active:not(:disabled) svg, .ytm-bar-nav-button:active svg { transform: scale(1); opacity: 0.8; }
    .ytm-bar-bar-button:focus-visible, .ytm-bar-nav-button:focus-visible { outline: 2px solid #8b8cf8; outline-offset: 1px; }
    @media (prefers-reduced-motion: reduce) {
      .ytm-bar-bar-button svg, .ytm-bar-nav-button svg { transition: none; }
      .ytm-bar-bar-button:hover:not(:disabled) svg, .ytm-bar-nav-button:hover svg { transform: none; }
    }
    .ytm-bar-bar-button.active { color: #8b8cf8; }
    .ytm-bar-bar-button:disabled { opacity: 0.35; cursor: default; background: transparent; }
    .ytm-bar-bar-divider { width: 1px; height: 22px; flex: none; margin: 0 6px; background: rgba(255, 255, 255, 0.14); }
    /* Узкое окно: сначала уходит то, что есть ещё где-то, управление и название остаются. */
    @media (max-width: 1180px) {
      ${BAR} { column-gap: 8px; grid-template-columns: minmax(160px, 1fr) minmax(300px, 420px) auto; }
      #ytm-bar-seek-back, #ytm-bar-seek-forward, #ytm-bar-lyrics { display: none !important; }
      ${BAR} .thumbnail-image-wrapper, ${BAR} .thumbnail-image-wrapper img { width: 44px !important; height: 44px !important; }
    }
    @media (max-width: 960px) {
      ${BAR} { padding: 0 8px; }
      ${BAR} .middle-controls-buttons, ${BAR} #volume-slider, #ytm-bar-queue, .ytm-bar-bar-divider { display: none !important; }
    }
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
    /* Внутренние полосы прокрутки не видны, пока курсор не над их блоком (правило владельца для всех окон). */
    ::-webkit-scrollbar-thumb { background: transparent; border-radius: 4px; }
    *:hover::-webkit-scrollbar-thumb { background: rgba(255,255,255,0.22); }
    ::-webkit-scrollbar-thumb:hover { background: rgba(255,255,255,0.35) !important; }
    ::-webkit-scrollbar-button, ::-webkit-scrollbar-corner { display: none; background: transparent; }
    /* Главная и другие подборки (09.11.2026). Лента фильтров и ряды карточек листаются стрелками и колесом: полоса под ними
       не нужна, край ленты гаснет, пока за ним есть ещё. Обложки скруглены и приподнимаются при наведении, строки песен подсвечиваются. */
    ytmusic-chip-cloud-renderer #chips { scrollbar-width: none !important; -webkit-mask-image: linear-gradient(90deg, #000 calc(100% - 56px), transparent); }
    /* На главной и в подборках фильтры переносятся на следующую строку: в одну ленту последний обрывался на середине
       (владелец, 09.11.2026). Отступ сверху был у каждого фильтра (40px), при переносе он раздвигал строки, теперь он у ленты. */
    ytmusic-browse-response ytmusic-chip-cloud-renderer #chips {
      flex-wrap: wrap !important; overflow: visible !important; height: auto !important; gap: 8px;
      padding: 40px 0 8px !important; -webkit-mask-image: none !important;
    }
    ytmusic-browse-response ytmusic-chip-cloud-chip-renderer { padding: 0 !important; margin: 0 !important; }
    ytmusic-browse-response ytmusic-chip-cloud-renderer .scroller:not(#chips) { display: none !important; }
    /* Поиск: шире (сайт держал 480px, и подсказка обрезалась на «подкасто»), мягкое стекло, ярче при наведении и вводе. */
    ytmusic-nav-bar .center-content { flex: 1 1 auto !important; max-width: 680px; }
    ytmusic-search-box { max-width: 640px !important; width: 100% !important; flex: 1 1 auto !important; }
    ytmusic-search-box .search-box {
      border-radius: 12px !important; background: rgba(255, 255, 255, 0.08) !important; border: 1px solid rgba(255, 255, 255, 0.12) !important;
      transition: background-color 140ms ease-out, border-color 140ms ease-out;
    }
    ytmusic-search-box .search-box:hover { background: rgba(255, 255, 255, 0.11) !important; }
    ytmusic-search-box[opened] .search-box, ytmusic-search-box .search-box:focus-within {
      background: rgba(255, 255, 255, 0.13) !important; border-color: rgba(255, 255, 255, 0.32) !important;
    }
    ytmusic-search-box input { text-overflow: ellipsis; }
    /* Значки справа от поиска: к правому краю окна, одной высоты и по одной линии. Раньше они липли к поиску,
       а аватар (26px среди кнопок по 40px) стоял ниже остальных (владелец, 09.11.2026). */
    ytmusic-nav-bar .right-content {
      margin-left: auto !important; flex: 0 0 auto !important; align-items: center !important;
      gap: 4px; padding: 0 24px 0 0 !important; box-sizing: border-box;
    }
    ytmusic-nav-bar .right-content > * { margin: 0 !important; align-self: center !important; }
    ytmusic-nav-bar .right-content > ytmusic-settings-button,
    ytmusic-nav-bar .right-content > ytmusic-cast-button {
      width: 40px; height: 40px; display: flex !important; align-items: center; justify-content: center;
    }
    ytmusic-chip-cloud-renderer #chips::-webkit-scrollbar, ytmusic-carousel #items::-webkit-scrollbar { display: none !important; }
    ytmusic-chip-cloud-chip-renderer { transition: transform 140ms ease-out; }
    ytmusic-chip-cloud-chip-renderer:hover { transform: translateY(-1px); }
    ytmusic-two-row-item-renderer ytmusic-thumbnail-renderer.image {
      border-radius: 12px !important; overflow: hidden; transition: transform 200ms ease-out, box-shadow 200ms ease-out;
    }
    ytmusic-two-row-item-renderer:hover ytmusic-thumbnail-renderer.image { transform: translateY(-4px); box-shadow: 0 12px 28px rgba(0, 0, 0, 0.5); }
    ytmusic-carousel ytmusic-responsive-list-item-renderer { border-radius: 10px; transition: background-color 140ms ease-out; }
    ytmusic-carousel ytmusic-responsive-list-item-renderer:hover { background-color: rgba(255, 255, 255, 0.07) !important; }
    ytmusic-carousel ytmusic-responsive-list-item-renderer ytmusic-thumbnail-renderer,
    ytmusic-carousel ytmusic-responsive-list-item-renderer img { border-radius: 6px !important; }
    ytmusic-carousel-shelf-renderer .previous-items-button, ytmusic-carousel-shelf-renderer .next-items-button {
      background: rgba(255, 255, 255, 0.06) !important; border: 1px solid rgba(255, 255, 255, 0.14) !important;
      transition: background-color 140ms ease-out;
    }
    ytmusic-carousel-shelf-renderer .previous-items-button:hover, ytmusic-carousel-shelf-renderer .next-items-button:hover {
      background: rgba(255, 255, 255, 0.14) !important;
    }
    @media (prefers-reduced-motion: reduce) {
      ytmusic-two-row-item-renderer:hover ytmusic-thumbnail-renderer.image, ytmusic-chip-cloud-chip-renderer:hover { transform: none; }
    }
    .ytm-bar-nav-button {
      width: 40px; height: 40px; padding: 8px; margin: 0; border: 0; border-radius: 50%;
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
  let modeResumeTimer = null;

  // Клип — другое видео: сайт грузит его поток, и песня стоит, пока он не готов. Проверяем часто, чтобы запустить сразу;
  // запас тот же, 5 с.
  const MODE_RESUME_STEP_MS = 100;
  const MODE_RESUME_TRIES = 50;

  function switchModeKeepingPlayback(video) {
    // Быстрое повторное переключение: прежнее ещё запускает песню, хотя на миг она на паузе. Остаётся одно: два нажимали бы «играть» по очереди.
    const wasPlaying = state().playing || modeResumeTimer !== null;
    clearInterval(modeResumeTimer);
    modeResumeTimer = null;
    // Сайт, сменив «Трек» на «Видео», сам запускает песню, даже стоявшую на паузе (замер 01.11.2026): пауза держится как
    // намерение, как и при переключении песни.
    const toggle = avToggle();
    if (!wasPlaying && toggle && (toggle.getAttribute('is-video-playback-mode-selected') === 'true') !== video) {
      switchUntil = Date.now() + SWITCH_SETTLE_MS;
      pauseAfterSwitch = true;
    }
    setVideoMode(video);
    if (!wasPlaying) return;
    let tries = 0;
    const stop = () => {
      clearInterval(modeResumeTimer);
      modeResumeTimer = null;
    };
    modeResumeTimer = setInterval(() => {
      tries += 1;
      const p = player();
      const v = p && p.querySelector('video');
      if (v && !v.paused) {
        stop();
      } else if (tries > MODE_RESUME_TRIES) {
        stop();
        report('mini', 'воспроизведение не возобновилось после переключения трек/видео');
      } else if (v && v.readyState >= 2) {
        click($('#play-pause-button'));
      }
    }, MODE_RESUME_STEP_MS);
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
    likeClaim = null;
    sendLike(videoId, status)
      .then(() => {
        // Сайт не обновляет кнопки после такого запроса: у играющей песни ставим отметку на кнопку сами,
        // иначе виджет и окно показывали старую отметку (аудит 31.10.2026).
        const like = likeRenderer();
        if (like && currentVideoId() === videoId) like.setAttribute('like-status', status);
      })
      .catch((err) => reportLikeFailed(videoId, err));
    return true;
  }

  // Песня, к которой относится кнопка отметки. После смены песни кнопка ещё 0,2–1,5 с принадлежит прошлой (замер 29.12.2026: номер
  // в плеере сменился через 0,1 с, у кнопки через 0,3 с), а виджет показывает следующую сразу: «Нравится» доставалось прошлой.
  function likeTarget() {
    const like = likeRenderer();
    const target = like && like.data && like.data.target;
    return (target && target.videoId) || '';
  }

  const LIKE_PRESS_WAIT_MS = 4000;
  const LIKE_PRESS_POLL_MS = 50;
  let likePress = null; // нажатие, которое ждёт свою песню

  // 0 — «Нравится», 1 — «Не нравится»: нажать для той песни, которую сейчас показывает виджет.
  function pressLikeButton(index) {
    const wanted = state().videoId;
    const press = () => { const like = likeRenderer(); return click(like && like.querySelectorAll('button')[index]); };
    const ready = () => { const target = likeTarget() || currentVideoId(); return target === wanted || target === pairOf(wanted); };
    // Повторное нажатие, пока ждём, отметку бы сняло: ждёт только одно. Другая кнопка отменяет прежнюю.
    if (likePress && likePress.videoId === wanted && likePress.index === index) return true;
    if (likePress) clearInterval(likePress.timer);
    likePress = null;
    if (!wanted || ready()) return press();
    const started = Date.now();
    const timer = setInterval(() => {
      const left = state().videoId !== wanted;
      if (!left && !ready() && Date.now() - started < LIKE_PRESS_WAIT_MS) return;
      clearInterval(timer);
      likePress = null;
      // Плеер уже на этой песне, а номер у кнопки незнакомый: за 4 с она давно переключилась.
      if (!left && (ready() || currentVideoId() === wanted)) press();
      else post({ type: 'error', message: `отметка не нажата: кнопка сайта не дошла до песни ${wanted}` });
    }, LIKE_PRESS_POLL_MS);
    likePress = { videoId: wanted, index, timer };
    return true;
  }

  // Отмена дизлайка: вернуть песню и поставить отметку. Сайт помнит дизлайк у себя и показывает его при возврате, даже если запрос
  // уже снял его на сервере (замер 02.11.2026), поэтому меняем отметку его же кнопкой, когда песня вернулась и кнопка обновилась.
  const LIKE_RETURN_WAIT_MS = 8000;
  const LIKE_RETURN_POLL_MS = 200;
  const LIKE_CLAIM_AFTER_CLICK_MS = 1500;

  function returnWithLike(videoId, status, playlistId, keepPause) {
    if (!/^[A-Za-z0-9_-]{11}$/.test(videoId || '') || !LIKE_PATHS[status]) return false;
    const started = Date.now();
    likeClaim = { videoId, status, until: started + LIKE_RETURN_WAIT_MS + LIKE_CLAIM_AFTER_CLICK_MS };
    if (!playTrack(videoId, playlistId, keepPause)) {
      likeClaim = null;
      return false;
    }
    const send = () => sendLike(videoId, status).catch((err) => reportLikeFailed(videoId, err));
    const timer = setInterval(() => {
      state();
      const like = likeRenderer();
      const ready = like && currentVideoId() === videoId && likeSong === videoId && likeAtSwitch === null;
      if (!ready && Date.now() - started < LIKE_RETURN_WAIT_MS) return;
      clearInterval(timer);
      const shown = like && like.getAttribute('like-status');
      if (!ready || shown === status) {
        // Кнопка уже с нужной отметкой: сайт не помнит дизлайк. Сервер всё равно получает её запросом.
        send();
      } else {
        const [likeButton, dislikeButton] = like.querySelectorAll('button');
        click(status === 'LIKE' || shown === 'LIKE' ? likeButton : dislikeButton);
      }
      if (likeClaim) likeClaim.until = Date.now() + LIKE_CLAIM_AFTER_CLICK_MS;
    }, LIKE_RETURN_POLL_MS);
    return true;
  }

  // Снова включить переключённую песню в той же очереди.
  function playTrack(videoId, playlistId, keepPause = false) {
    if (!/^[A-Za-z0-9_-]{11}$/.test(videoId || '')) return false;
    if (keepPause) holdPauseThroughSwitch();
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
  // От команды приложения до конца восстановления: всё это время песню сайта нельзя записывать как последнюю.
  let restoreRequested = false;

  function restore(session) {
    if (!session || !session.videoId) return false;
    const started = Date.now();
    restoreRequested = true;
    const begin = () => {
      const p = player();
      if (!$('ytmusic-app') || !p) {
        if (Date.now() - started < RESTORE_WAIT_MS) {
          setTimeout(begin, 500);
          return;
        }
        restoreRequested = false;
        report('restore', `плеер не появился за ${RESTORE_WAIT_MS / 1000} с`);
        pushState();
        return;
      }
      restoring = { videoId: session.videoId, position: session.position || 0, wasMuted: (p.isMuted && p.isMuted()) || !!session.muted, seeked: false, seekRetries: 0, resume: !!session.resume };
      setTimeout(finishRestore, RESTORE_WAIT_MS);
      if (p.mute) p.mute(); // чтобы при старте Windows не прозвучал кусок трека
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
      setTimeout(seekWithoutLoading, RESTORE_NAVIGATE_RETRY_MS);
      return;
    }
    if (!queued) report('restore', `очередь сайта не появилась за ${RESTORE_QUEUE_WAIT_MS / 1000} с`);
    const endpoint = { videoId: session.videoId };
    if (session.playlistId) endpoint.playlistId = session.playlistId;
    navigateToRestored(endpoint, 0);
  }

  // Сайт молча теряет переход, поданный в неудачный момент: 03.11.2026 осталась его прошлая песня на 0:00. Повторяем, пока не откроется.
  function navigateToRestored(endpoint, retries) {
    navigateWatch(endpoint);
    setTimeout(() => {
      if (!restoring) return;
      if (currentVideoId() === restoring.videoId) seekWithoutLoading();
      else if (retries < RESTORE_NAVIGATE_RETRIES) navigateToRestored(endpoint, retries + 1);
    }, RESTORE_NAVIGATE_RETRY_MS);
  }

  // Плеер на паузе не грузит открытую песню: loadeddata не приходит, и секунда терялась (замер 04.11.2026). Плеер запоминает
  // перемотку и начнёт с неё, поэтому ждать загрузку незачем: иначе песня ещё до 30 с оставалась бы без звука.
  function seekWithoutLoading() {
    const p = player();
    if (!restoring || restoring.seeked || !p || currentVideoId() !== restoring.videoId) return;
    p.seekTo(restoring.position, true);
    p.pauseVideo();
    restoring.seeked = true;
    settleRestoreLater();
  }

  function handleRestore() {
    const p = player();
    if (!restoring || !p || currentVideoId() !== restoring.videoId) return;
    p.pauseVideo();
    // Перемотка до загрузки песни теряется: песня оставалась в начале при каждом запуске (замер 01.11.2026). Ждём её данные: придёт loadeddata.
    const video = p.querySelector('video');
    if (restoring.position > RESTORE_MIN_POSITION_S && (!video || video.readyState < 1)) return;
    if (!restoring.seeked && restoring.position > RESTORE_MIN_POSITION_S) {
      p.seekTo(restoring.position, true);
      p.pauseVideo();
    }
    restoring.seeked = true;
    settleRestoreLater();
  }

  // Событий за восстановление приходит много. Таймер один: иначе проверка места срабатывала бы через миллисекунды после перемотки.
  let restoreSettleTimer = 0;

  function settleRestoreLater() {
    clearTimeout(restoreSettleTimer);
    restoreSettleTimer = setTimeout(finishRestore, RESTORE_SETTLE_MS);
  }

  // Запуск по API не срабатывает на плеере, который поднял сам сайт: если песня стоит, нажимаем кнопку.
  function resumeAfterRestore(p) {
    p.playVideo();
    setTimeout(() => {
      const current = player();
      const video = current && current.querySelector('video');
      if (video && video.paused) click($('#play-pause-button'));
    }, RESUME_CHECK_MS);
  }

  function finishRestore() {
    if (!restoring) return;
    // Ошибка здесь не должна оставить страницу без звука, а сохранение песни выключенным.
    try {
      const p = player();
      // Песня открылась поздно, и перемотки ещё не было.
      if (!restoring.seeked && currentVideoId() === restoring.videoId) {
        seekWithoutLoading();
        if (restoring.seeked) return;
      }
      // Сайт мог вернуть песню в начало после перемотки: повторяем, пока не встанет, но не вечно.
      if (p && restoring.seeked && restoring.position > RESTORE_MIN_POSITION_S && restoring.seekRetries < RESTORE_SEEK_RETRIES
          && Math.abs(p.getCurrentTime() - restoring.position) > RESTORE_MIN_POSITION_S) {
        restoring.seekRetries += 1;
        p.seekTo(restoring.position, true);
        p.pauseVideo();
        settleRestoreLater();
        return;
      }
      if (currentVideoId() !== restoring.videoId) report('restore', `песня ${restoring.videoId} не открылась, на месте ${currentVideoId()}`);
      if (p) {
        if (restoring.resume) resumeAfterRestore(p);
        else p.pauseVideo();
        if (!restoring.wasMuted && p.unMute) p.unMute();
      }
    } catch (err) {
      report('restore', err);
    }
    restoring = null;
    restoreRequested = false;
    pushState();
  }

  // ---------- кнопка «Включить микс» в нижней панели сайта ----------
  function barButton(id, icon, label, action) {
    const btn = document.createElement('button');
    btn.id = id;
    btn.type = 'button';
    btn.className = 'ytm-bar-bar-button';
    btn.setAttribute('aria-label', label);
    btn.title = label;
    btn.appendChild(iconSvg(icon, 24));
    btn.addEventListener('click', (e) => { e.stopPropagation(); action(); });
    return btn;
  }

  function barDivider() {
    const line = document.createElement('span');
    line.className = 'ytm-bar-bar-divider';
    return line;
  }

  const SEEK_STEP_S = 10;
  function seekBy(delta) {
    const p = player();
    if (!p || !p.seekTo || !p.getCurrentTime) return;
    p.seekTo(Math.max(0, p.getCurrentTime() + delta), true);
    pushState();
  }

  // Вкладки страницы плеера: очередь и текст. Повторное нажатие закрывает страницу.
  const QUEUE_TAB = 0;
  const LYRICS_TAB = 1;
  const playerTab = (index) => document.querySelectorAll('ytmusic-player-page tp-yt-paper-tab')[index];
  const tabShown = (index) => { const tab = playerTab(index); return playerPageOpen() && !!tab && tab.getAttribute('aria-selected') === 'true'; };

  function togglePlayerTab(index) {
    if (tabShown(index)) {
      togglePlayerPage();
      pushState();
      return;
    }
    if (!playerPageOpen()) togglePlayerPage();
    setTimeout(() => {
      click(playerTab(index));
      pushState();
    }, 0);
  }

  function ensurePlayerBar() {
    const transport = $('ytmusic-player-bar .left-controls-buttons');
    const modes = $('ytmusic-player-bar .right-controls-buttons');
    if (!transport || !modes) return;
    if (!document.getElementById(MIX_BUTTON_ID)) {
      transport.append(
        barButton('ytm-bar-seek-back', 'Replay10', 'Назад на 10 секунд', () => seekBy(-SEEK_STEP_S)),
        barButton('ytm-bar-seek-forward', 'Forward10', 'Вперёд на 10 секунд', () => seekBy(SEEK_STEP_S)),
        barButton(MIX_BUTTON_ID, 'Sensors', 'Включить микс по этой песне', toggleMix),
        barButton('ytm-bar-clip', 'SmartDisplay', 'Показать клип над панелью', () => post({ type: 'command', name: 'toggleMini' })),
        barButton('ytm-bar-queue', 'QueueMusic', 'Очередь', () => togglePlayerTab(QUEUE_TAB)),
        barButton('ytm-bar-lyrics', 'Lyrics', 'Текст песни', () => togglePlayerTab(LYRICS_TAB)));
    }
    arrangePageButtons();
  }

  // ---------- кнопки программы на сайте: расстановка из редактора во вкладке настроек ----------
  // Части через «;»: 0 — слева от кнопок плеера, 1 — справа от них, 2 — справа перед кнопками сайта, 3 — верхняя панель;
  // «|» — черта. Части 0 и 1 стоят в одном ряду с кнопками сайта: место задаёт свойство order (у кнопок сайта оно 0).
  const PAGE_BUTTONS_DEFAULT = 'shuffle,seekBack;seekForward,repeat;mix,clip,|,queue,lyrics;history';
  const TRANSPORT_ORDER_BASE = 100;
  const PAGE_BUTTON_IDS = ['shuffle', 'repeat', 'seekBack', 'seekForward', 'mix', 'clip', 'queue', 'lyrics', 'history'];
  const LAYOUT_DIVIDER_CLASS = 'ytm-bar-layout-divider';
  let pageButtons = PAGE_BUTTONS_DEFAULT;

  // Перемешать и повтор — кнопки самого сайта со всей его логикой: их только переносят. Запасная #expand-repeat остаётся на месте.
  function pageButton(id) {
    switch (id) {
      case 'shuffle': return $('ytmusic-player-bar .shuffle');
      case 'repeat': return $('ytmusic-player-bar .repeat:not(#expand-repeat)');
      case 'seekBack': return document.getElementById('ytm-bar-seek-back');
      case 'seekForward': return document.getElementById('ytm-bar-seek-forward');
      case 'mix': return document.getElementById(MIX_BUTTON_ID);
      case 'clip': return document.getElementById('ytm-bar-clip');
      case 'queue': return document.getElementById('ytm-bar-queue');
      case 'lyrics': return document.getElementById('ytm-bar-lyrics');
      case 'history': return document.getElementById('ytm-bar-history');
      default: return null;
    }
  }

  function pageZones() {
    const zones = pageButtons.split(';').map((z) => z.split(',').filter((id) => id === '|' || PAGE_BUTTON_IDS.includes(id)));
    return zones.length === 4 ? zones : PAGE_BUTTONS_DEFAULT.split(';').map((z) => z.split(','));
  }

  // Место в ряду кнопок плеера: слева от кнопок сайта отрицательное, справа положительное.
  const transportOrder = (zone, index, count) => (zone === 0 ? index - count - TRANSPORT_ORDER_BASE : TRANSPORT_ORDER_BASE + index);

  // Уже стоит как надо: каждая кнопка в своей части и по порядку, убранные спрятаны. Проверка каждые полсекунды, перестановка — только при расхождении.
  function pageButtonsInPlace(zones, hosts) {
    const placed = new Set();
    for (let z = 0; z < zones.length; z++) {
      let previous = null;
      zones[z].forEach((id, index) => {
        if (id === '|' || placed.has('!')) return;
        const el = pageButton(id);
        if (!el || !hosts[z]) return;
        placed.add(id);
        const wrongOrder = z < 2
          ? el.style.order !== String(transportOrder(z, index, zones[z].length))
          : previous && !(previous.compareDocumentPosition(el) & Node.DOCUMENT_POSITION_FOLLOWING);
        if (el.parentElement !== hosts[z] || el.style.display === 'none' || wrongOrder) placed.add('!');
        previous = el;
      });
    }
    if (placed.has('!')) return false;
    return PAGE_BUTTON_IDS.every((id) => placed.has(id) || !pageButton(id) || pageButton(id).style.display === 'none');
  }

  function arrangePageButtons(force = false) {
    const transport = $('ytmusic-player-bar .left-controls-buttons');
    const modes = $('ytmusic-player-bar .right-controls-buttons');
    const nav = $('ytmusic-nav-bar .right-content') || $('ytmusic-nav-bar #right-content');
    const hosts = [transport, transport, modes, nav];
    const zones = pageZones();
    if (!transport || !modes || (!force && pageButtonsInPlace(zones, hosts))) return;
    document.querySelectorAll(`.${LAYOUT_DIVIDER_CLASS}`).forEach((d) => d.remove());
    const element = (id) => {
      if (id !== '|') return pageButton(id);
      const line = barDivider();
      line.classList.add(LAYOUT_DIVIDER_CLASS);
      return line;
    };
    const used = new Set(zones.flat());
    for (const id of PAGE_BUTTON_IDS) {
      const el = pageButton(id);
      // С «important»: правило выше держит «Перемешать» и «Повтор» видимыми в узком окне и сильнее обычного display.
      if (el && used.has(id)) el.style.removeProperty('display');
      else if (el) el.style.setProperty('display', 'none', 'important');
    }
    for (const z of [0, 1]) {
      zones[z].forEach((id, index) => {
        const el = element(id);
        if (!el) return;
        el.style.order = String(transportOrder(z, index, zones[z].length));
        transport.appendChild(el);
      });
    }
    // Справа — перед кнопками сайта, и черта между ними. Перенесённым сюда кнопкам место в ряду плеера не нужно.
    const right = zones[2].map(element).filter(Boolean);
    if (right.length > 0) right.push(element('|'));
    for (const el of right.reverse()) {
      el.style.order = '';
      modes.prepend(el);
    }
    if (nav) for (const el of zones[3].map(element).filter(Boolean).reverse()) { el.style.order = ''; nav.prepend(el); }
  }

  function setPageButtons(text) {
    if (typeof text !== 'string' || text === pageButtons) return;
    pageButtons = text;
    // Без проверки «уже на месте»: она не видит черту, и перестановка одной черты не доходила до сайта.
    arrangePageButtons(true);
  }

  function paintPlayerBar(s) {
    const mix = document.getElementById(MIX_BUTTON_ID);
    if (!mix) return;
    const label = s.mixActive ? 'Выключить микс' : 'Включить микс по этой песне';
    mix.classList.toggle('active', s.mixActive);
    mix.setAttribute('aria-label', label);
    mix.title = label;
    const clip = document.getElementById('ytm-bar-clip');
    if (clip) {
      clip.disabled = !s.hasVideo;
      clip.title = s.hasVideo ? 'Показать клип над панелью' : 'У этого трека нет клипа';
    }
    const queue = document.getElementById('ytm-bar-queue');
    if (queue) queue.classList.toggle('active', tabShown(QUEUE_TAB));
    const lyrics = document.getElementById('ytm-bar-lyrics');
    const lyricsTab = playerTab(LYRICS_TAB);
    if (lyrics) {
      lyrics.classList.toggle('active', tabShown(LYRICS_TAB));
      lyrics.disabled = !!lyricsTab && lyricsTab.hasAttribute('disabled');
      lyrics.title = lyrics.disabled ? 'У этой песни нет текста' : 'Текст песни';
    }
    // Сайт пишет здесь название без «feat.», полное есть в очереди. На обещанной песне сайт ещё показывает прошлую обложку.
    const title = $('ytmusic-player-bar .title');
    if (title && s.title && s.videoId === currentVideoId() && title.textContent !== s.title) {
      title.textContent = s.title;
      title.title = s.title;
    }
  }

  // Кадры лавы за стеклом окна: только картинка PNG в data:, иначе сообщение пропускается.
  // Программа считает 12 кадров в секунду (больше — заметно дороже для процессора), а холст плавно переводит
  // прошлый кадр в новый за время до следующего: капли движутся без рывков (просьба владельца 12.11.2026).
  // Перерисовка не чаще 60 раз в секунду и только пока идёт переход: на паузе кадров нет, и холст стоит.
  const LAVA_FRAME = /^lava:(data:image\/png;base64,[A-Za-z0-9+/=]+)$/;
  const LAVA_DRAW_MS = 16;
  const LAVA_FADE_MIN_MS = 40;
  const LAVA_FADE_MAX_MS = 250;
  const lava = { canvas: null, ctx: null, snap: null, from: null, to: null, start: 0, fade: 0, arrived: 0, drawn: 0, raf: 0, seq: 0 };

  function lavaCanvas(width, height) {
    if (!lava.canvas || !lava.canvas.isConnected) {
      if (!document.body) return false;
      lava.canvas = document.createElement('canvas');
      lava.canvas.id = LAVA_ID;
      document.body.appendChild(lava.canvas);
      lava.ctx = lava.canvas.getContext('2d');
      lava.snap = document.createElement('canvas');
      lava.from = null;
      lava.to = null;
    }
    if (lava.canvas.width !== width || lava.canvas.height !== height) {
      lava.canvas.width = lava.snap.width = width;
      lava.canvas.height = lava.snap.height = height;
      lava.from = null;
    }
    return !!lava.ctx;
  }

  function drawLava(now) {
    lava.raf = 0;
    const t = Math.min(1, (now - lava.start) / lava.fade);
    if (t < 1 && now - lava.drawn < LAVA_DRAW_MS) {
      lava.raf = requestAnimationFrame(drawLava);
      return;
    }
    lava.drawn = now;
    const ctx = lava.ctx;
    ctx.globalAlpha = 1;
    if (lava.from) ctx.drawImage(lava.from, 0, 0);
    ctx.globalAlpha = lava.from ? t : 1;
    ctx.drawImage(lava.to, 0, 0);
    ctx.globalAlpha = 1;
    if (t < 1) lava.raf = requestAnimationFrame(drawLava);
  }

  function showLavaFrame(img) {
    if (!lavaCanvas(img.naturalWidth, img.naturalHeight)) return;
    const now = performance.now();
    // Переход ещё идёт: начинаем от того, что видно сейчас, а не от прошлого кадра, — без скачка.
    if (lava.to) {
      const snap = lava.snap.getContext('2d');
      snap.clearRect(0, 0, lava.snap.width, lava.snap.height);
      snap.drawImage(lava.canvas, 0, 0);
      lava.from = lava.snap;
    }
    lava.fade = Math.min(LAVA_FADE_MAX_MS, Math.max(LAVA_FADE_MIN_MS, now - lava.arrived));
    lava.arrived = now;
    lava.to = img;
    lava.start = now;
    if (!lava.raf) lava.raf = requestAnimationFrame(drawLava);
  }

  function onLavaFrame(url) {
    const seq = ++lava.seq;
    const img = new Image();
    // load, а не decode(): decode() ждёт отрисовки и в невидимой вкладке не завершается.
    img.onload = () => { if (seq === lava.seq) showLavaFrame(img); };
    img.onerror = () => report('lava', 'кадр не открылся');
    img.src = url;
  }

  try {
    window.chrome?.webview?.addEventListener('message', (e) => {
      const m = typeof e.data === 'string' ? LAVA_FRAME.exec(e.data) : null;
      if (m) onLavaFrame(m[1]);
    });
  } catch (err) {
    report('lava', err);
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
      const key = JSON.stringify(s);
      if (key !== last) {
        last = key;
        post(s);
      }
      // После отправки и отдельно: сбой в оформлении сайта не должен останавливать виджет.
      try {
        paintGlassCover(s.artwork);
        paintPlayerBar(s);
      } catch (err) {
        report('paint', err);
      }
    } catch (err) {
      report('state', err);
    }
  }

  // Нажатие на отметку: кнопки виджета и окна нажимают те же кнопки сайта. Статус читается на перехвате, до ответа сайта.
  document.addEventListener('click', (e) => {
    const button = e.target.closest && e.target.closest('button');
    const renderer = button && button.closest('ytmusic-player-bar ytmusic-like-button-renderer');
    if (!renderer) return;
    const [likeButton, dislikeButton] = renderer.querySelectorAll('button');
    const status = renderer.getAttribute('like-status');
    if (button === likeButton && status !== 'LIKE') post({ type: 'command', name: 'reactLike' });
    else if (button === dislikeButton && status !== 'DISLIKE') {
      post({ type: 'command', name: 'reactDislike' });
      const p = player();
      const video = p ? p.querySelector('video') : null;
      // Сайт включает следующую песню, даже если стояла пауза: пауза остаётся (просьба владельца 02.11.2026).
      if (video && video.paused) holdPauseThroughSwitch();
      // Сначала отметка до нажатия, затем дизлайк этой песни: сайт переключит её раньше, чем обновит кнопку.
      likeAtSwitch = null;
      pushState();
      likeClaim = { videoId: currentVideoId(), status: 'DISLIKE', until: Date.now() + DISLIKE_CLICK_MS };
      pushState();
      skipIfDislikedSongStays(currentVideoId());
    }
  }, true);

  // Сайт после дизлайка сам переключает песню, но владелец видел, что клип остался (01.11.2026). Если песня с дизлайком всё ещё
  // играет, переключаем сами. Дизлайк успели отменить: песня остаётся.
  const DISLIKE_SKIP_WAIT_MS = 2500;

  function skipIfDislikedSongStays(videoId) {
    setTimeout(() => {
      const like = likeRenderer();
      if (currentVideoId() === videoId && like && like.getAttribute('like-status') === 'DISLIKE') skip(1, pauseAfterSwitch);
    }, DISLIKE_SKIP_WAIT_MS);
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
    for (const [where, fn] of [['player-bar', ensurePlayerBar], ['audio-only', enforceAudio], ['like-watch', watchLike], ['app-chrome', ensureAppChrome]]) {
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
    pause,
    next: () => skip(1),
    previous: () => skip(-1),
    like: () => pressLikeButton(0),
    dislike: () => pressLikeButton(1),
    seek: (seconds) => { const p = player(); if (!p || !p.seekTo) return false; p.seekTo(Math.max(0, seconds), true); pushState(); return true; },
    setVolume,
    toggleMute: () => { const ok = click(playerBar() && playerBar().querySelector('.volume')); pushState(); return ok; },
    shuffle: () => click(playerBar() && playerBar().querySelector('.shuffle')),
    cycleRepeat: () => click(playerBar() && playerBar().querySelector('.repeat')),
    selectChip,
    toggleMix,
    setMini,
    setMiniOnTop,
    setMiniSize,
    restore,
    setLike,
    returnWithLike,
    playTrack,
    setPrefs: (p) => {
      // Только при настоящей смене: настройки присылаются при любом их изменении, а нажатие «Трек» на сайте ставит паузу.
      if (typeof p.audioOnly === 'boolean' && p.audioOnly !== prefs.audioOnly) { prefs.audioOnly = p.audioOnly; audioEnforcedFor = ''; }
      if (typeof p.glassPage === 'boolean') document.documentElement.classList.toggle(GLASS_CLASS, p.glassPage);
      if (typeof p.lavaPage === 'boolean') document.documentElement.classList.toggle(LAVA_CLASS, p.lavaPage);
      if (typeof p.lavaOpacity === 'number') document.documentElement.style.setProperty('--ytm-bar-lava-opacity', String(Math.min(1, Math.max(0.1, p.lavaOpacity))));
      if (typeof p.accent === 'string') document.documentElement.style.setProperty('--ytm-bar-accent', p.accent);
      if (typeof p.buttons === 'string') setPageButtons(p.buttons);
      return true;
    },
  };
})();
