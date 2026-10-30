using YtmBar.Shell;

namespace YtmBar.Tests;

public sealed class TaskbarLayoutTests
{
    // Панель владельца 30.10.2026: виджеты погоды 6–158, «Пуск» 430, значки до 1491, трей с 1668.
    private static readonly Span Frame = new(0, 1920);
    private static readonly Span[] OwnerTaskbar =
    [
        new(6, 158),
        new(430, 475),
        new(475, 1491),
        new(1668, 1920),
    ];

    [Fact]
    public void FindSlot_UsesWidestGap_WhenTrayGapTooNarrow()
    {
        var slot = TaskbarLayout.FindSlot(Frame, OwnerTaskbar, trayLeft: 1668, preferredWidth: 320, minWidth: 180);

        Assert.Equal(new Span(158 + TaskbarLayout.Margin, 430 - TaskbarLayout.Margin), slot);
    }

    [Fact]
    public void FindSlot_PrefersTrayGap_AndHugsTray_WhenWidgetFits()
    {
        Span[] fewIcons = [new(430, 475), new(475, 800), new(1668, 1920)];

        var slot = TaskbarLayout.FindSlot(Frame, fewIcons, trayLeft: 1668, preferredWidth: 320, minWidth: 180);

        Assert.Equal(new Span(1668 - TaskbarLayout.Margin - 320, 1668 - TaskbarLayout.Margin), slot);
    }

    [Fact]
    public void FindSlot_KeepsReserveFromCenteredIcons()
    {
        var slot = TaskbarLayout.FindSlot(Frame, OwnerTaskbar, trayLeft: 1668, preferredWidth: 320, minWidth: 180,
            reserve: 24);

        // Промежуток 158–430: слева отступ 8, справа отступ 8 и запас 24 под сдвиг значков.
        Assert.Equal(new Span(166, 430 - TaskbarLayout.Margin - 24), slot);
    }

    [Fact]
    public void FindSlot_ReturnsNull_WhenNoGapFitsMinimum()
    {
        Span[] full = [new(0, 900), new(1000, 1920)];

        Assert.Null(TaskbarLayout.FindSlot(Frame, full, trayLeft: 1000, preferredWidth: 320, minWidth: 180));
    }

    [Fact]
    public void FreeGaps_MergesOverlappingElements()
    {
        Span[] overlapping = [new(100, 300), new(200, 400), new(600, 700)];

        var gaps = TaskbarLayout.FreeGaps(new Span(0, 1000), overlapping);

        Assert.Equal([new Span(0, 100), new Span(400, 600), new Span(700, 1000)], gaps);
    }
}
