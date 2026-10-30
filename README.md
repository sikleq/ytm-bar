# YTM Bar

Отдельное приложение для YouTube Music на Windows 11: сайт music.youtube.com внутри своего окна
(WebView2, вход в аккаунт Google прямо в приложении), значок в трее, кнопка «Включить микс по этой песне».
Дальше по плану: виджет в панели задач и всплывающее окно с перемоткой и громкостью (идея FluentFlyout).

## Сборка и запуск

```
dotnet build
dotnet test
src\YtmBar\bin\Debug\net10.0-windows\YtmBar.exe
```

Нужны .NET 10 SDK и Microsoft Edge WebView2 Runtime (есть в Windows 11).

## Как устроено

| Часть | Файл |
|---|---|
| Окно с сайтом, вход, ссылки | `src/YtmBar/MainWindow.xaml.cs`, `Core/LinkPolicy.cs` |
| Мост к плееру сайта | `src/YtmBar/Player/PlayerBridge.cs`, `Assets/player.js` |
| Трей | `src/YtmBar/Shell/TrayIcon.cs` |
| Иконки (Material Symbols, Apache 2.0) | `assets/icons/*.svg` → `python tools/gen_icons.py` |

Данные приложения (вход, кэш, журнал): `%LOCALAPPDATA%\YtmBar`.

## Микс по песне

Повторяет пункт сайта «Включить микс»: переход `watchEndpoint { videoId, playlistId: RDAMVM<id>, params: wAEB }`
внутри страницы. Без `params` сайт молча игнорирует микс по уже играющей песне. Сначала берётся настоящий
пункт из меню плеера, собранный вручную только как запасной вариант.

## Отладка

`set WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9333`, затем запустить приложение:
страница доступна по CDP на `http://127.0.0.1:9333`.
