using System.Runtime.InteropServices;
using YtmBar.Core;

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
}
