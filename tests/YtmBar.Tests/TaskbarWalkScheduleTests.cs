using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class TaskbarWalkScheduleTests
{
    private static readonly DateTime Start = new(2026, 11, 3, 12, 0, 0, DateTimeKind.Utc);
    private static readonly TaskbarShape Shape = new(1, 0, 1000, 1920, 1048, 1600, 96, 42);

    private readonly TaskbarWalkSchedule _schedule = new();

    // Прогон по секундам: сколько обходов сделано за столько-то секунд, если все они удались.
    private int WalksDuring(int seconds, TaskbarShape shape, DateTime from)
    {
        var walks = 0;
        for (var i = 0; i < seconds; i++)
        {
            var now = from.AddSeconds(i);
            if (!_schedule.ShouldWalk(shape, now))
                continue;
            _schedule.Walked(now);
            walks++;
        }
        return walks;
    }

    [Fact]
    public void FirstCheck_Walks()
    {
        Assert.True(_schedule.ShouldWalk(Shape, Start));
    }

    // Замер 03.11.2026: раз в секунду Проводник рос на 10 МБ в час.
    [Fact]
    public void QuietPanel_WalksRarely()
    {
        WalksDuring(10, Shape, Start);
        var after = Start.AddSeconds(10);
        Assert.Equal(60, WalksDuring(900, Shape, after));
    }

    [Fact]
    public void Change_WalksSeveralTimes_ThenStops()
    {
        WalksDuring(10, Shape, Start);
        var after = Start.AddSeconds(10);
        Assert.Equal(TaskbarWalkSchedule.WalksAfterChange, WalksDuring(10, Shape with { Windows = 43 }, after));
    }

    [Theory]
    [InlineData(2, 0, 0, 0, 0, 0, 0u, 0L)] // Проводник перезапущен
    [InlineData(0, 1, 0, 0, 0, 0, 0u, 0L)] // панель сдвинулась
    [InlineData(0, 0, 0, 1, 0, 0, 0u, 0L)]
    [InlineData(0, 0, 0, 0, 0, 1, 0u, 0L)] // трей вырос
    [InlineData(0, 0, 0, 0, 0, 0, 1u, 0L)] // другой масштаб
    [InlineData(0, 0, 0, 0, 0, 0, 0u, 1L)] // окно открыли или закрыли
    public void AnyPartOfShape_CountsAsChange(long handle, int left, int top, int right, int bottom, int tray, uint dpi, long windows)
    {
        var first = new TaskbarShape(0, 0, 0, 0, 0, 0, 0, 0);
        _schedule.ShouldWalk(first, Start);
        for (var i = 0; i < TaskbarWalkSchedule.WalksAfterChange; i++)
            _schedule.Walked(Start);
        Assert.False(_schedule.ShouldWalk(first, Start));
        Assert.True(_schedule.ShouldWalk(new TaskbarShape(handle, left, top, right, bottom, tray, dpi, windows), Start));
    }

    // Ошибка обхода или открытый «Пуск»: Walked не вызывается, и обход повторяется, а не ждёт подстраховку.
    [Fact]
    public void WalkNotCounted_IsRepeatedNextCheck()
    {
        WalksDuring(10, Shape, Start);
        var after = Start.AddSeconds(10);
        Assert.False(_schedule.ShouldWalk(Shape, after));
        var due = after.Add(TaskbarWalkSchedule.Fallback);
        Assert.True(_schedule.ShouldWalk(Shape, due));
        Assert.True(_schedule.ShouldWalk(Shape, due.AddSeconds(1)));
        _schedule.Walked(due.AddSeconds(1));
        Assert.False(_schedule.ShouldWalk(Shape, due.AddSeconds(2)));
    }

    [Theory]
    [InlineData(true, 0L, false, true)] // обычное окно
    [InlineData(false, 0L, false, false)] // спрятанное
    [InlineData(true, TaskbarWindows.ExToolWindow, false, false)] // всплывающая панель, окно в трее
    [InlineData(true, 0L, true, false)] // диалог или подсказка своего окна
    [InlineData(true, TaskbarWindows.ExAppWindow, true, true)]
    [InlineData(true, TaskbarWindows.ExAppWindow | TaskbarWindows.ExToolWindow, false, true)]
    public void HasButton_FollowsWindowsRule(bool visible, long exStyle, bool owned, bool expected)
    {
        Assert.Equal(expected, TaskbarWindows.HasButton(visible, exStyle, owned));
    }

    // Окна перечисляются по глубине: переключение между окнами обхода вызывать не должно.
    [Fact]
    public void Sum_DoesNotDependOnOrder()
    {
        var one = unchecked(TaskbarWindows.Term(100, false) + TaskbarWindows.Term(200, false) + TaskbarWindows.Term(300, true));
        var other = unchecked(TaskbarWindows.Term(300, true) + TaskbarWindows.Term(100, false) + TaskbarWindows.Term(200, false));
        Assert.Equal(one, other);
    }

    [Fact]
    public void Term_DependsOnWindowAndCloak()
    {
        Assert.NotEqual(TaskbarWindows.Term(100, false), TaskbarWindows.Term(101, false));
        Assert.NotEqual(TaskbarWindows.Term(100, false), TaskbarWindows.Term(100, true));
    }
}
