using Microsoft.Web.WebView2.Core;
using YtmBar.Player;

namespace YtmBar.Tests;

public sealed class PageRetryTests
{
    [Theory]
    [InlineData(CoreWebView2WebErrorStatus.Disconnected, true)]   // вход в Windows, сети ещё нет
    [InlineData(CoreWebView2WebErrorStatus.HostNameNotResolved, true)]
    [InlineData(CoreWebView2WebErrorStatus.OperationCanceled, false)]   // ушли со страницы сами
    [InlineData(CoreWebView2WebErrorStatus.CertificateCommonNameIsIncorrect, false)]
    public void ShouldRetry_OnlyNetworkErrors(CoreWebView2WebErrorStatus status, bool expected) =>
        Assert.Equal(expected, PageRetry.ShouldRetry(status));

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, 10)]
    [InlineData(3, 40)]
    [InlineData(4, 60)]
    [InlineData(50, 60)]
    public void Delay_GrowsUpToAMinute(int failures, int seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), PageRetry.Delay(failures));
}
