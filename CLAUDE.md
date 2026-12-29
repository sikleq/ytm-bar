# YTM Bar — правила разработки

Как устроено: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md). Что менялось: [CHANGELOG.md](CHANGELOG.md), дописывать при каждом
заметном изменении.

## Сборка и тесты

```
dotnet build
dotnet test
```

Перед сборкой закрыть запущенный `YtmBar.exe`: файл занят. Снимки вкладки настроек без экрана:
`YTMBAR_SHOT=<папка> dotnet test --filter SettingsShot`.

## Код

- Новая логика с понятным входом и выходом — в `Core/`, с тестами в `tests/YtmBar.Tests`. Исправление — с тестом, который без него падает.
- На странице сайта (`Assets/player.js`) без `innerHTML`: YouTube требует Trusted Types.
- Цвета окон над панелью — из `Shell/PopupInk.cs`, размеры и скругления — из `Shell/UiScale.cs`, а не числами на месте.
- Кадр прозрачного окна на панели задач дорог: перерисовывать только то, что изменилось.
- Иконки — Material Symbols в `assets/icons`, после замены `python tools/gen_icons.py`.

## Проверка вживую

1. Запустить с отладочным портом: `set WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9333`, затем exe.
   Пока порт открыт, любая программа на компьютере может подключиться к странице с вашим входом: после проверки перезапустить без него.
2. Состояние страницы — `window.__ytmBar.state()`. Команды приложению —
   `window.chrome.webview.postMessage({type:'command', name:'toggleFlyout'})`, ещё `toggleMini`, `toggleVolume`, `showSettings`, `undo`.
3. Журнал: `%LOCALAPPDATA%\YtmBar\log.txt`.

## Нельзя

- Класть в репозиторий содержимое `%LOCALAPPDATA%\YtmBar`: там вход Google, кэш и настройки.
