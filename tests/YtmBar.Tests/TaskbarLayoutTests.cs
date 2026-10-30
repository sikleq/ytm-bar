using YtmBar.Core;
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

        // Промежуток 158–430: слева отступ, справа отступ и запас 24 под сдвиг значков.
        Assert.Equal(new Span(158 + TaskbarLayout.Margin, 430 - TaskbarLayout.Margin - 24), slot);
    }

    [Fact]
    public void FindSlot_StaysInCurrentGap_WhenStartMenuHidesIcons()
    {
        var current = TaskbarLayout.FindSlot(Frame, OwnerTaskbar, 1668, 320, 180);
        // «Пуск» открыт: Windows отдала только виджеты погоды и трей — справа «появилось» огромное место.
        Span[] partial = [new(6, 158), new(430, 475), new(1668, 1920)];

        var slot = TaskbarLayout.FindSlot(Frame, partial, 1668, 320, 180, current: current);

        Assert.Equal(current, slot);
    }

    [Fact]
    public void FindSlot_KeepsLeftEdge_WhenSnapshotShowsOnlyTray()
    {
        // Запись 30.10.2026: при открытии «Пуска» в снимке был только трей, и виджет уезжал 164–479 → 1188–1662.
        var current = new Span(164, 479);
        Span[] onlyTray = [new(1668, 1920)];

        var slot = TaskbarLayout.FindSlot(Frame, onlyTray, 1668, 320 + 44, 210 + 44, reserve: 10, current: current);

        Assert.Equal(164, slot!.Value.Left);
    }

    [Fact]
    public void FindSlot_MovesAway_WhenCurrentGapIsTaken()
    {
        var current = new Span(166, 420);
        Span[] crowded = [new(6, 158), new(200, 1491), new(1668, 1920)];

        var slot = TaskbarLayout.FindSlot(Frame, crowded, 1668, 320, 150, current: current);

        Assert.NotNull(slot);
        Assert.True(slot.Value.Left >= 1491, $"виджет должен уйти к трею, а он в {slot}");
    }

    [Fact]
    public void StillFree_IsFalse_WhenSomethingOverlaps()
    {
        Assert.True(TaskbarLayout.StillFree(new Span(1600, 1650), Frame, OwnerTaskbar));
        Assert.False(TaskbarLayout.StillFree(new Span(1480, 1530), Frame, OwnerTaskbar));
    }

    [Fact]
    public void FindSlot_ReturnsNull_WhenNoGapFitsMinimum()
    {
        Span[] full = [new(0, 900), new(1000, 1920)];

        Assert.Null(TaskbarLayout.FindSlot(Frame, full, trayLeft: 1000, preferredWidth: 320, minWidth: 180));
    }

    [Fact]
    public void FindBarsSlot_NearTray_HugsTray()
    {
        var widget = new Span(166, 398);

        var slot = TaskbarLayout.FindBarsSlot(Frame, OwnerTaskbar, 1668, widget, 54, BarsPlacement.NearTray);

        Assert.Equal(new Span(1668 - TaskbarLayout.TrayMargin - 54, 1668 - TaskbarLayout.TrayMargin), slot);
    }

    [Fact]
    public void FindBarsSlot_NextToWidget_SitsRightAfterWidget_WhenFree()
    {
        var widget = new Span(166, 300);

        var slot = TaskbarLayout.FindBarsSlot(Frame, OwnerTaskbar, 1668, widget, 54, BarsPlacement.NextToWidget);

        Assert.Equal(new Span(300 + TaskbarLayout.Margin / 2, 300 + TaskbarLayout.Margin / 2 + 54), slot);
    }

    [Fact]
    public void FindBarsSlot_NextToWidget_FallsBackToTray_WhenNoRoomAfterWidget()
    {
        var widget = new Span(166, 398); // до «Пуска» (430) остаётся 32 px, полоскам нужно 54

        var slot = TaskbarLayout.FindBarsSlot(Frame, OwnerTaskbar, 1668, widget, 54, BarsPlacement.NextToWidget);

        Assert.Equal(new Span(1668 - TaskbarLayout.TrayMargin - 54, 1668 - TaskbarLayout.TrayMargin), slot);
    }

    [Fact]
    public void FindBarsSlot_Hidden_ReturnsNull() =>
        Assert.Null(TaskbarLayout.FindBarsSlot(Frame, OwnerTaskbar, 1668, null, 54, BarsPlacement.Hidden));

    [Fact]
    public void SplitGroup_PutsVolumeOnTheRight()
    {
        var (widget, volume) = TaskbarLayout.SplitGroup(new Span(166, 398), volumeWidth: 40, gap: 4);

        Assert.Equal(new Span(166, 354), widget);
        Assert.Equal(new Span(358, 398), volume);
    }

    [Fact]
    public void FreeGaps_MergesOverlappingElements()
    {
        Span[] overlapping = [new(100, 300), new(200, 400), new(600, 700)];

        var gaps = TaskbarLayout.FreeGaps(new Span(0, 1000), overlapping);

        Assert.Equal([new Span(0, 100), new Span(400, 600), new Span(700, 1000)], gaps);
    }
}
