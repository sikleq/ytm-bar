using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class MiniPlacementTests
{
    private static readonly PixelRect AboveWidget = new(126, 836, 320, 180);
    private static readonly PixelRect[] OneMonitor = [new(0, 0, 1920, 1032)];

    private static AppSettings Saved(int? left = null, int? top = null, int? width = null, int? height = null) =>
        new() { MiniLeft = left, MiniTop = top, MiniWidth = width, MiniHeight = height };

    [Fact]
    public void KeepBottom_GrowsUp_WhenWindowGetsTaller() =>
        Assert.Equal(new PixelRect(100, 700, 384, 300), MiniPlacement.KeepBottom(new PixelRect(100, 800, 384, 300), oldHeight: 200));

    [Fact]
    public void KeepBottom_ShrinksDown_WhenWindowGetsShorter() =>
        Assert.Equal(new PixelRect(100, 900, 384, 200), MiniPlacement.KeepBottom(new PixelRect(100, 800, 384, 200), oldHeight: 300));

    [Fact]
    public void InsideArea_PullsWindowUp_WhenItRunsUnderTaskbar() =>
        Assert.Equal(new PixelRect(100, 732, 384, 300), MiniPlacement.InsideArea(new PixelRect(100, 800, 384, 300), OneMonitor[0]));

    [Fact]
    public void InsideArea_ShowsTop_WhenWindowIsTallerThanArea() =>
        Assert.Equal(0, MiniPlacement.InsideArea(new PixelRect(100, 800, 384, 2000), OneMonitor[0]).Top);

    [Fact]
    public void InsideArea_KeepsWindow_WhenItFits() =>
        Assert.Equal(new PixelRect(100, 100, 384, 300), MiniPlacement.InsideArea(new PixelRect(100, 100, 384, 300), OneMonitor[0]));

    [Fact]
    public void Choose_UsesAboveWidget_WhenNothingSaved() =>
        Assert.Equal(AboveWidget, MiniPlacement.Choose(Saved(), AboveWidget, OneMonitor));

    [Fact]
    public void Choose_UsesSavedPlace_WhenOnScreen() =>
        Assert.Equal(new PixelRect(1500, 100, 320, 180), MiniPlacement.Choose(Saved(1500, 100), AboveWidget, OneMonitor));

    [Fact]
    public void Choose_UsesSavedSize_AboveWidgetToo()
    {
        Assert.Equal(new PixelRect(100, 100, 480, 270), MiniPlacement.Choose(Saved(100, 100, 480, 270), AboveWidget, OneMonitor));
        Assert.Equal(AboveWidget with { Width = 480, Height = 270 }, MiniPlacement.Choose(Saved(width: 480, height: 270), AboveWidget, OneMonitor));
    }

    [Fact]
    public void Choose_IgnoresSavedPlace_OnDisconnectedMonitor() =>
        Assert.Equal(AboveWidget, MiniPlacement.Choose(Saved(2500, 100), AboveWidget, OneMonitor));

    [Fact]
    public void Choose_IgnoresBrokenSize() =>
        Assert.Equal(AboveWidget, MiniPlacement.Choose(Saved(width: 10, height: 5), AboveWidget, OneMonitor));

    [Fact]
    public void Choose_KeepsSavedPlace_WhenMostlyVisible()
    {
        // Сдвинут за правый край на 160 из 320 — видно 50% (мало); на 100 — видно 69%.
        Assert.Equal(AboveWidget, MiniPlacement.Choose(Saved(1760, 100), AboveWidget, OneMonitor));
        Assert.Equal(new PixelRect(1700, 100, 320, 180), MiniPlacement.Choose(Saved(1700, 100), AboveWidget, OneMonitor));
    }

    [Fact]
    public void KeepAspect_KeepsVideo16x9_AndOppositeCornerStill()
    {
        // Тянем правый нижний угол: левый верхний (100, 100) на месте, видео 480×270 (16:9) внутри рамки 6.
        var r = MiniPlacement.KeepAspect(new PixelRect(100, 100, 492, 999), draggingLeft: false, draggingTop: false, border: 6);
        Assert.Equal(new PixelRect(100, 100, 492, 270 + 12), r);

        // Тянем левый верхний угол: правый нижний (592, 370) на месте.
        var l = MiniPlacement.KeepAspect(new PixelRect(60, 40, 532, 330), draggingLeft: true, draggingTop: true, border: 6);
        Assert.Equal(592, l.Right);
        Assert.Equal(370, l.Bottom);
        Assert.Equal((int)Math.Round((532 - 12) * 9.0 / 16.0) + 12, l.Height);
    }

    [Fact]
    public void KeepAspect_ClampsWidth() =>
        Assert.Equal(MiniPlacement.MinWidth, MiniPlacement.KeepAspect(new PixelRect(0, 0, 50, 50), false, false, 6).Width);
}
