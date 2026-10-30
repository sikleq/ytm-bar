using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class MiniPlacementTests
{
    private static readonly PixelRect AboveWidget = new(126, 836, 320, 180);
    private static readonly PixelRect[] OneMonitor = [new(0, 0, 1920, 1032)];

    [Fact]
    public void Choose_UsesAboveWidget_WhenNothingSaved() =>
        Assert.Equal(AboveWidget, MiniPlacement.Choose(null, null, AboveWidget, OneMonitor));

    [Fact]
    public void Choose_UsesSavedPlace_WhenOnScreen() =>
        Assert.Equal(new PixelRect(1500, 100, 320, 180), MiniPlacement.Choose(1500, 100, AboveWidget, OneMonitor));

    [Fact]
    public void Choose_IgnoresSavedPlace_OnDisconnectedMonitor() =>
        Assert.Equal(AboveWidget, MiniPlacement.Choose(2500, 100, AboveWidget, OneMonitor));

    [Fact]
    public void Choose_KeepsSavedPlace_WhenMostlyVisible()
    {
        // Наполовину за правым краем — меньше 60% видно, а сдвинут на 100 из 320 — видно 69%.
        Assert.Equal(AboveWidget, MiniPlacement.Choose(1760, 100, AboveWidget, OneMonitor));
        Assert.Equal(new PixelRect(1700, 100, 320, 180), MiniPlacement.Choose(1700, 100, AboveWidget, OneMonitor));
    }
}
