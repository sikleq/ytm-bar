# YTM Bar — правила разработки

Отвечать по-русски. Как устроено: `docs/ARCHITECTURE.md`. Что менялось: `CHANGELOG.md` (дописывать при каждом изменении).

## Сборка и тесты

```
dotnet build
dotnet test
```

Перед сборкой закрыть запущенный `YtmBar.exe` (файл занят). Новая логика с понятным входом и выходом — в `Core/`
с тестами в `tests/YtmBar.Tests`. Иконки: положить SVG Material Symbols в `assets/icons`, затем `python tools/gen_icons.py`.

## Проверка вживую

1. Запуск с отладочным портом: `set WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9333`, затем exe.
2. Страница: `python tools/dev/cdp_check.py "<js>"` (Playwright `connect_over_cdp`).
3. Запросы сайта при действии: `python tools/dev/cdp_mix_probe.py "<js-действие>"`.
4. Мини-экран целиком: `python tools/dev/mini_flow.py [--keep]`.
5. Панель задач: `tools/dev/probe_taskbar.ps1` (геометрия, кнопки), `tools/dev/shot_taskbar.ps1` (снимок полосы).
6. Кнопка виджета по AutomationId: `tools/dev/invoke_widget.ps1 -Id ClipButton` (скрытые при наведении кнопки не видны UIA;
   синтетический клик PostMessage виджет не принимает).
7. Команды приложению со страницы: `window.chrome.webview.postMessage({type:'command', name:'toggleFlyout'|'toggleMini'|'exitMini'|'resetMini'})`;
   снимок всплывающего окна `tools/dev/shot_flyout.py`, мини-экран `tools/dev/mini_hittest.py`.
8. Журнал: `%LOCALAPPDATA%\YtmBar\log.txt` (UTF-8; в PowerShell 5 читать с `-Encoding UTF8`).

## Нельзя

- Класть в репозиторий что-то из `%LOCALAPPDATA%\YtmBar` (вход Google, кэш, настройки) и снимки экрана (`tools/dev/*.png`).
- Нажимать в тестах «Нравится»/«Не нравится» на аккаунте владельца без его согласия.
- `innerHTML` в `player.js` (Trusted Types на YouTube) и подсказки `title`/ToolTip без просьбы владельца
  (на кнопках виджета и сайта подсказки владелец попросил сам 30.10.2026).
