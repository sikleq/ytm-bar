using Microsoft.Web.WebView2.Core;
using YtmBar.Core;

namespace YtmBar.Player;

/// <summary>
/// Что делать, когда упал процесс встроенного браузера. Без процесса страницы или самого браузера музыка молчит, а кнопки не
/// работают до перезапуска. Видеокарту, звук и прочие вспомогательные процессы WebView2 поднимает сам.
/// </summary>
public static class BrowserRecovery
{
    public static bool ShouldRestart(CoreWebView2ProcessFailedKind kind, bool restartedBefore, TimeSpan uptime) =>
        kind is CoreWebView2ProcessFailedKind.BrowserProcessExited or CoreWebView2ProcessFailedKind.RenderProcessExited
        && (!restartedBefore || uptime >= RenderRecovery.MinUptimeAfterRestart);
}
