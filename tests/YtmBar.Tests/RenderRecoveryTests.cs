using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Tests;

public sealed class RenderRecoveryTests
{
    private static readonly COMException RenderFailure = new("UCEERR_RENDERTHREADFAILURE", unchecked((int)0x88980406));

    [Fact]
    public void Restarts_WhenRenderingBroke() =>
        Assert.True(RenderRecovery.ShouldRestart(RenderFailure, restartedBefore: false, TimeSpan.FromSeconds(5)));

    [Fact]
    public void Restarts_WhenWrappedInAnotherError() =>
        Assert.True(RenderRecovery.ShouldRestart(new InvalidOperationException("x", RenderFailure), restartedBefore: false, TimeSpan.Zero));

    [Fact]
    public void DoesNotRestart_OnOtherErrors()
    {
        Assert.False(RenderRecovery.ShouldRestart(new InvalidOperationException("x"), restartedBefore: false, TimeSpan.FromHours(1)));
        Assert.False(RenderRecovery.ShouldRestart(new COMException("x", unchecked((int)0x80004005)), restartedBefore: false, TimeSpan.FromHours(1)));
    }

    [Fact]
    public void DoesNotLoop_WhenRestartDidNotHelp() =>
        Assert.False(RenderRecovery.ShouldRestart(RenderFailure, restartedBefore: true, TimeSpan.FromSeconds(30)));

    [Fact]
    public void Restarts_AgainAfterLongUptime() =>
        Assert.True(RenderRecovery.ShouldRestart(RenderFailure, restartedBefore: true, TimeSpan.FromHours(3)));

    private sealed class MemoryError(string stack) : OutOfMemoryException
    {
        public override string StackTrace => stack;
    }

    // Стек из журнала 25.12.2026: dwm упал, а отрисовка сообщала о нехватке памяти.
    [Theory]
    [InlineData("   at System.Windows.Media.Composition.DUCE.Channel.SyncFlush()", true)]
    [InlineData("   at System.Windows.Interop.HwndTarget.UpdateWindowSettings(Boolean enableRenderTarget)", true)]
    [InlineData("   at YtmBar.Core.LavaLamp.Step()", false)]
    public void MemoryFailure_CountsOnlyWhenItComesFromRendering(string stack, bool expected) =>
        Assert.Equal(expected, RenderRecovery.IsRenderMemoryFailure(new MemoryError(stack)));

    [Fact]
    public void MemoryFailure_WaitsLongerAfterRestart()
    {
        Assert.True(RenderRecovery.ShouldRestartAfterMemoryFailure(restartedBefore: false, TimeSpan.Zero));
        Assert.False(RenderRecovery.ShouldRestartAfterMemoryFailure(restartedBefore: true, TimeSpan.FromMinutes(9)));
        Assert.True(RenderRecovery.ShouldRestartAfterMemoryFailure(restartedBefore: true, TimeSpan.FromMinutes(10)));
    }

    [Fact]
    public void Watch_NeedsThreeFailuresWithinAMinute()
    {
        var start = new DateTime(2026, 12, 25, 22, 26, 12);
        var watch = new RenderFailureWatch();

        Assert.False(watch.Hit(start));
        Assert.False(watch.Hit(start.AddSeconds(22)));
        Assert.False(watch.Hit(start.AddSeconds(70)));
        Assert.True(watch.Hit(start.AddSeconds(72)));
    }

    [Theory]
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessExited, false, 5, true)]
    [InlineData(CoreWebView2ProcessFailedKind.BrowserProcessExited, false, 5, true)]
    [InlineData(CoreWebView2ProcessFailedKind.BrowserProcessExited, true, 30, false)]
    [InlineData(CoreWebView2ProcessFailedKind.BrowserProcessExited, true, 90, true)]
    [InlineData(CoreWebView2ProcessFailedKind.GpuProcessExited, false, 5, false)]
    [InlineData(CoreWebView2ProcessFailedKind.RenderProcessUnresponsive, false, 5, false)]
    public void BrowserFailure_RestartsOnlyWhenPageIsGone(CoreWebView2ProcessFailedKind kind, bool restartedBefore, int uptimeSeconds, bool expected) =>
        Assert.Equal(expected, BrowserRecovery.ShouldRestart(kind, restartedBefore, TimeSpan.FromSeconds(uptimeSeconds)));
}
