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

        Assert.Equal(new Span(158 + TaskbarLayout.Margin, 430 - TaskbarLayout.TrayMargin), slot);
    }

    [Fact]
    public void FindSlot_KeepsPreferredWidth_NextToWeather_WhenGapIsWide()
    {
        // Поиск убран с панели: «Пуск» сдвинулся вправо, промежуток 158–615 шире желаемого.
        Span[] noSearch = [new(6, 158), new(615, 1300), new(1668, 1920)];

        var slot = TaskbarLayout.FindSlot(Frame, noSearch, 1668, preferredWidth: 364, minWidth: 254,
            current: new Span(164, 607));

        Assert.Equal(new Span(158 + TaskbarLayout.Margin, 158 + TaskbarLayout.Margin + 364), slot);
    }

    [Fact]
    public void FindSlot_GapToStart_MatchesGapBeforeTray()
    {
        Span[] fewIcons = [new(6, 158), new(430, 475), new(475, 800), new(1668, 1920)];

        var nearStart = TaskbarLayout.FindSlot(Frame, OwnerTaskbar, 1668, 320, 180)!.Value;
        var bars = TaskbarLayout.FindBarsSlot(Frame, fewIcons, 1668, null, 54, BarsPlacement.NearTray)!.Value;

        Assert.Equal(1668 - bars.Right, 430 - nearStart.Right);
    }

    [Theory]
    [InlineData(BarsWidth.Narrow)]
    [InlineData(BarsWidth.Wide)]
    public void BarsWidth_IsSmallButton_WhenCollapsed(BarsWidth width)
    {
        Assert.Equal(TaskbarBars.CollapsedWidthDip, TaskbarBars.WidthDip(new AppSettings { BarsWidth = width, BarsCollapsed = true }));
        Assert.True(TaskbarBars.WidthDip(new AppSettings { BarsWidth = width }) > TaskbarBars.CollapsedWidthDip);
    }

    // Тесно у трея: блок ужимается до свободного места, а не пропадает и не уезжает (просьба владельца 10.11.2026).
    [Fact]
    public void FitBarsWidth_ShrinksToTheFreeGap()
    {
        var frame = new Span(0, 1000);
        var occupied = new List<Span> { new(0, 700), new(900, 1000) };

        var fit = TaskbarLayout.FitBarsWidth(frame, occupied, 900, null, 400, 40, BarsPlacement.NearTray);

        Assert.NotNull(fit);
        Assert.InRange(fit.Value, 40, 199);
        Assert.NotNull(TaskbarLayout.FindBarsSlot(frame, occupied, 900, null, fit.Value, BarsPlacement.NearTray));
        Assert.Null(TaskbarLayout.FindBarsSlot(frame, occupied, 900, null, fit.Value + 4, BarsPlacement.NearTray));
    }

    [Fact]
    public void FitBarsWidth_KeepsWantedWidth_WhenItFits() =>
        Assert.Equal(64, TaskbarLayout.FitBarsWidth(new Span(0, 1000), [new Span(0, 300), new Span(900, 1000)], 900, null, 64, 40, BarsPlacement.NearTray));

    [Fact]
    public void FitBarsWidth_NoRoomEvenForTheSmallest() =>
        Assert.Null(TaskbarLayout.FitBarsWidth(new Span(0, 1000), [new Span(0, 870), new Span(900, 1000)], 900, null, 64, 40, BarsPlacement.NearTray));

    [Fact]
    public void FindSlot_HugsTray_WhenOnlyTrayGapFits()
    {
        Span[] crowdedLeft = [new(6, 158), new(300, 1200), new(1668, 1920)];

        var slot = TaskbarLayout.FindSlot(Frame, crowdedLeft, trayLeft: 1668, preferredWidth: 320, minWidth: 180);

        Assert.Equal(new Span(1668 - TaskbarLayout.TrayMargin - 320, 1668 - TaskbarLayout.TrayMargin), slot);
    }

    [Fact]
    public void FindSlot_PrefersWeatherSide_EvenWhenTrayGapFits()
    {
        Span[] fewIcons = [new(6, 158), new(629, 1000), new(1640, 1920)];

        var slot = TaskbarLayout.FindSlot(Frame, fewIcons, trayLeft: 1640, preferredWidth: 364, minWidth: 254);

        Assert.Equal(158 + TaskbarLayout.Margin, slot!.Value.Left);
    }

    [Fact]
    public void FindSlot_ReturnsFromTray_WhenWeatherSideFreesUp()
    {
        // Запись 31.10.2026: виджет стоял у трея 1302–1666, место у погоды 158–629 было свободно.
        Span[] owner = [new(6, 158), new(629, 1291), new(1668, 1920)];

        var slot = TaskbarLayout.FindSlot(Frame, owner, trayLeft: 1668, preferredWidth: 364, minWidth: 254,
            current: new Span(1302, 1666));

        Assert.Equal(158 + TaskbarLayout.Margin, slot!.Value.Left);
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

        var slot = TaskbarLayout.FindSlot(Frame, onlyTray, 1668, 320 + 44, 210 + 44, current: current);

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

    [Theory]
    [InlineData(1032, 1080, true)]   // кнопка на панели 1032–1080
    [InlineData(1040, 1072, true)]   // значок трея ниже высоты панели, но на ней
    [InlineData(980, 1030, false)]   // подсказка значка у даты: над панелью
    [InlineData(700, 1031, false)]   // окно скрытых значков: высокое, но над панелью
    public void SitsOnBar_IgnoresPopupsAboveTaskbar(double top, double bottom, bool expected)
    {
        Assert.Equal(expected, TaskbarLayout.SitsOnBar(top, bottom, barTop: 1032, barBottom: 1080));
    }

    [Fact]
    public void ClipToTray_KeepsBarsAtTray_WhenPressedChevronHighlightSticksOut()
    {
        // Запись 30.10.2026: при нажатой «^» в снимке был элемент 1628–1674, трей с 1636, полоски 1602–1634.
        Span[] snapshot = [new(629, 1291), new(1628, 1674), new(1636, 1920)];
        var occupied = snapshot.Select(s => TaskbarLayout.ClipToTray(s, 1636));

        var bars = TaskbarLayout.FindBarsSlot(Frame, occupied, 1636, null, 32, BarsPlacement.NearTray);

        Assert.Equal(new Span(1636 - TaskbarLayout.TrayMargin - 32, 1636 - TaskbarLayout.TrayMargin), bars);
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
    public void KeepOrMoveBars_ReturnsToTray_WhenTrayGapFreedUp()
    {
        // При запуске у трея было тесно, полоски встали после значков (1491+6); теперь у трея свободно.
        var stuck = new Span(1497, 1551);
        var atTray = new Span(1668 - TaskbarLayout.TrayMargin - 54, 1668 - TaskbarLayout.TrayMargin);

        Assert.Equal(atTray, TaskbarLayout.KeepOrMoveBars(stuck, previousStillFree: true, atTray, trayLeft: 1668));
    }

    [Fact]
    public void KeepOrMoveBars_KeepsPrevious_WhenFreshIsNotAtTray()
    {
        var previous = new Span(1497, 1551);

        Assert.Equal(previous, TaskbarLayout.KeepOrMoveBars(previous, previousStillFree: true, new Span(200, 254), trayLeft: 1668));
    }

    // Числа из журнала 01.11.2026: Win+Shift+S расширяет трей с 1668 до 1640, через несколько секунд обратно.
    private static readonly Span BarsAtTray = new(1634, 1666);
    private static readonly Span BarsAfterTrayGrew = new(1606, 1638);

    [Fact]
    public void KeepOrMoveBars_Waits_WhenTrayGrewForAMoment()
    {
        var slot = TaskbarLayout.KeepOrMoveBars(BarsAtTray, previousStillFree: false, BarsAfterTrayGrew, trayLeft: 1640,
            TimeSpan.FromSeconds(8));

        Assert.Equal(BarsAtTray, slot);
    }

    // Значок в трее пропал: полоски не бегут к трею сразу, иначе мигающий значок гоняет их весь день (журнал 29.12.2026).
    [Theory]
    [InlineData(20, false)]
    [InlineData(299, false)]
    [InlineData(300, true)]
    public void KeepOrMoveBars_ReturnsToTray_OnlyWhenTrayIsCalm(int calmSeconds, bool returns)
    {
        var slot = TaskbarLayout.KeepOrMoveBars(BarsAfterTrayGrew, previousStillFree: true, BarsAtTray, trayLeft: 1668,
            trayCalmFor: TimeSpan.FromSeconds(calmSeconds));

        Assert.Equal(returns ? BarsAtTray : BarsAfterTrayGrew, slot);
    }

    [Fact]
    public void KeepOrMoveBars_ReturnsFromAnotherGapAtOnce_EvenWhenTrayJustChanged()
    {
        var atTray = new Span(1612, 1666);

        Assert.Equal(atTray, TaskbarLayout.KeepOrMoveBars(new Span(1497, 1551), previousStillFree: true, atTray, trayLeft: 1668,
            trayCalmFor: TimeSpan.Zero));
    }

    [Fact]
    public void KeepOrMoveBars_GivesWay_WhenTrayStaysGrown()
    {
        var slot = TaskbarLayout.KeepOrMoveBars(BarsAtTray, previousStillFree: false, BarsAfterTrayGrew, trayLeft: 1640,
            TaskbarLayout.TrayGrowthHold);

        Assert.Equal(BarsAfterTrayGrew, slot);
    }

    [Theory]
    [InlineData(1640, true)]
    [InlineData(1668, false)]
    public void RanIntoTray_OnlyWhenTrayReachesBars(int trayLeft, bool expected) =>
        Assert.Equal(expected, TaskbarLayout.RanIntoTray(BarsAtTray, trayLeft));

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
