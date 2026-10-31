using Microsoft.Web.WebView2.Core;

namespace YtmBar.Player;

/// <summary>Когда и как скоро повторять загрузку страницы, которая не открылась.</summary>
public static class PageRetry
{
    private static readonly TimeSpan First = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(1);

    /// <summary>Повторять только ошибки сети: отменённый переход или ошибку сертификата повтор не исправит.</summary>
    public static bool ShouldRetry(CoreWebView2WebErrorStatus status) => status is
        CoreWebView2WebErrorStatus.Disconnected
        or CoreWebView2WebErrorStatus.CannotConnect
        or CoreWebView2WebErrorStatus.HostNameNotResolved
        or CoreWebView2WebErrorStatus.ConnectionAborted
        or CoreWebView2WebErrorStatus.ConnectionReset
        or CoreWebView2WebErrorStatus.Timeout
        or CoreWebView2WebErrorStatus.ServerUnreachable
        or CoreWebView2WebErrorStatus.Unknown;

    /// <summary>5 с, 10, 20, 40, дальше раз в минуту.</summary>
    public static TimeSpan Delay(int failuresBefore) =>
        TimeSpan.FromTicks(Math.Min(Longest.Ticks, First.Ticks << Math.Min(failuresBefore, 10)));
}
