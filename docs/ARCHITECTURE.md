# Как устроен YTM Bar

## Части

| Файл | Роль |
|---|---|
| `App.xaml.cs` | Запуск: одна копия, настройки, автозапуск, связывает окно, трей, панель задач; мини-экран; восстановление песни |
| `MainWindow.xaml.cs` | WebView2 с music.youtube.com, политика ссылок, мини-режим окна, запуск скрытым |
| `Player/PlayerBridge.cs` | Команды странице (`window.__ytmBar.*`) и разбор её сообщений |
| `Assets/player.js` | Скрипт внутри страницы: состояние плеера, кнопки, микс, трек/клип, мини-экран, восстановление |
| `Core/*` | Чистая логика с тестами: состояние, ссылки, настройки, сессия, спектр, место мини-экрана |
| `Shell/TaskbarHost.cs` | Раз в секунду раскладывает виджет и полоски по панели задач, тема, захват звука |
| `Shell/TaskbarChildWindow.cs` | Прозрачное окно, встроенное в `Shell_TrayWnd` |
| `Shell/TaskbarWidget.xaml(.cs)` | Виджет плеера |
| `Shell/TaskbarBars.cs`, `BarsVisualizer.cs`, `AudioSpectrum.cs` | Полоски и их звук |
| `Shell/SettingsMenu.cs`, `TrayIcon.cs` | Меню настроек и трей (WinForms) |
| `Shell/FlyoutWindow.xaml(.cs)` | Всплывающее окно плеера над виджетом |
| `MainWindow.Mini.cs` | Мини-экран: окно-инструмент поверх всех, растягивание 16:9, перетаскивание |
| `Resources/Controls.xaml` | Общие стили: кнопки-иконки, блоки, ползунок, «таблетки» фильтров |

## Страница и приложение

- `player.js` подключается в каждый документ до загрузки (`AddScriptToExecuteOnDocumentCreated`), только в верхнем окне.
- Страница шлёт сообщения `postMessage`: `{type:"state"}` по событиям видео (play/pause/…, задержка 3–13 мс) и раз
  в секунду, если что-то изменилось; `{type:"error"}` один раз на каждую ошибку; `{type:"command"}` (exitMini, toggleMini).
- Приложение принимает сообщения только от `https://music.youtube.com`, команды только из списка.
- Команды странице вызываются через `ExecuteScriptAsync`, параметры сериализуются в JSON, id песен проверяются регуляркой.

## Особенности сайта (проверено 30.10.2026)

| Что | Как |
|---|---|
| Переход без перезагрузки | `ytmusic-app` + `CustomEvent('yt-navigate', {detail:{endpoint:{watchEndpoint}}})` |
| Микс по песне | Пункт меню «Включить микс»: `watchEndpoint {videoId, playlistId: RDAMVM<id>, params: "wAEB"}`. Без `params` микс по уже играющей песне молча игнорируется. Сначала берётся настоящий пункт из `ytmusic-menu-renderer.data.items` |
| Похожие треки | Любая песня продолжается очередью RDAMVM, пока включено «Автовоспроизведение» (`#automix`, aria-pressed). Микс выкл = прежняя очередь или выключить автовоспроизведение |
| Играет ли | `#movie_player video` (`paused`): статус `getPlayerState()` запаздывает; на странице бывает несколько `<video>` |
| Пауза/играть | Клик по `#play-pause-button` (API `playVideo()` не работает на восстановленном сайтом плеере) |
| Трек/клип | `ytmusic-av-toggle`: `.song-button` / `.video-button`, атрибуты `is-video-playback-mode-selected`, `audio-only-playback-available`, `selected-item-has-video`. Переключение ставит паузу, поэтому воспроизведение возобновляется |
| Лайки | `ytmusic-player-bar ytmusic-like-button-renderer`: атрибут `like-status`, кнопки [0] нравится, [1] не нравится |
| Trusted Types | `innerHTML` запрещён: SVG и кнопки собираются через `createElement(NS)` |
| Мини-экран | Страница плеера задаёт систему координат через transform: она растягивается на окно, закрытая открывается на время мини-режима; прячутся `#side-panel` (вкладки «Далее/Текст») и элементы управления; `app-region: drag` + `IsNonClientRegionSupportEnabled` делают видео «заголовком» окна |
| Громкость | Только через ползунок `#volume-slider` (`value` + событие `change`): у него своя шкала (60 = 29% у плеера), `setVolume` API ползунок не двигает |
| Повтор, перемешать | Атрибут `repeat-mode` (NONE/ALL/ONE) у `ytmusic-player-bar`, кнопки `.repeat` (по кругу) и `.shuffle` |
| Фильтры микса | `ytmusic-player-page ytmusic-chip-cloud-chip-renderer`, выбранный с атрибутом `is-selected`; `chip-style=STYLE_TRANSPARENT` — это «Сохранить», не фильтр |
| Вход | `accounts.google.com` → `www.youtube.com/signin` → `accounts.google.<страна>/SetSID`: всё это остаётся внутри (LinkPolicy). Ключ доступа (passkey) Windows может не найти — выбрать «Другой способ входа» |

## Панель задач

- Окно становится дочерним `Shell_TrayWnd` (`WS_CHILD` + `SetParent`), поэтому прячется вместе с панелью в полноэкранных
  приложениях. `SetWindowPos(HWND_TOP)`: иначе слой XAML самой панели закрывает окно.
- Свободное место ищется через UI Automation (кнопки панели) раз в секунду: сначала у трея, иначе самый широкий промежуток.
  Запас 24 DIP со стороны значков: значки по центру сдвигаются на полкнопки при открытии программ.
- Перед первым показом окно ставится на место скрытым, иначе WPF на миг показал бы его поверх значков.
- Прозрачные пиксели прозрачного окна пропускают мышь: фон блоков почти прозрачный (`#01000000`) или полупрозрачный.
- `ElementNotAvailableException`: кнопка исчезла во время обхода — пропускается, ошибки пишутся в журнал один раз.

## Мини-экран

- Окно приложения без рамки, `Topmost`, `WS_EX_TOOLWINDOW` (нет в Alt+Tab), скругление и цвет рамки через DWM.
- Перетаскивание: CSS `app-region: drag` на видео + `CoreWebView2Settings.IsNonClientRegionSupportEnabled`
  (WebView2 отвечает HTCAPTION). Двойной клик по такому «заголовку» глушится (`WM_NCLBUTTONDBLCLK`), иначе окно
  развернулось бы.
- В зоне перетаскивания страница не видит мышь, поэтому верхние углы 64×48 — `app-region: no-drag`, в них кнопки.
- Растягивание: `System.Windows.Shell.WindowChrome` (ResizeBorderThickness 6) + WebView2 с отступом 6, чтобы кольцо
  по краям принадлежало окну; `WM_SIZING` держит видео 16:9 (`MiniPlacement.KeepAspect`).
- Проверка без мыши: `tools/dev/mini_hittest.py` (ответы WM_NCHITTEST в центре, на кольце и в углах).

## Звук для полосок

- WASAPI process loopback (NAudio 3.3 `WasapiRecorderBuilder.WithProcessLoopback`) по процессу браузера WebView2
  (`CoreWebView2.BrowserProcessId`) с деревом процессов. По `YtmBar.exe` с деревом — тишина (проверено), сам звук
  играет в процессе `audio.mojom.AudioService` под браузером WebView2.
- FFT 2048 с окном Ханна → 4…32 полосы по логарифму 40 Гц – 16 кГц (`SpectrumMath`) → уровень относительно опорной
  громкости, которая быстро растёт и медленно спадает.
- Нет звука или захват недоступен: случайная анимация.

## Запуск и восстановление

- `--tray` (автозапуск): окно на миг показывается за экраном (WebView2 нужен показанный HWND) и прячется.
- Последняя песня сохраняется при смене трека и раз в 15 с (без события Changed), на выходе — точная секунда.
- При запуске: переход к песне с заглушённым звуком, пауза и перемотка на сохранённую секунду, затем звук обратно.
