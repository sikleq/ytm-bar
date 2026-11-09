using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class HotkeyTests
{
    [Theory]
    [InlineData("Ctrl+Alt+Space")]
    [InlineData("Ctrl+Alt+Right")]
    [InlineData("Ctrl+Shift+Win+P")]
    [InlineData("Alt+Num+")]
    [InlineData("Ctrl+=")]
    [InlineData("F5")]
    public void Parse_ThenFormat_GivesTheSameText(string text)
    {
        var hotkey = Hotkey.Parse(text);

        Assert.NotNull(hotkey);
        Assert.Equal(text, hotkey.Value.Format());
    }

    // Одна буква или буква с Shift мешала бы печатать в любой программе.
    [Theory]
    [InlineData("A")]
    [InlineData("Shift+A")]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Nothing")]
    [InlineData("")]
    [InlineData(null)]
    public void Parse_RejectsWhatCannotBeAHotkey(string? text)
    {
        Assert.Null(Hotkey.Parse(text));
    }

    [Fact]
    public void Parse_IgnoresCaseAndSpaces()
    {
        Assert.Equal(new Hotkey(HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x20), Hotkey.Parse(" ctrl + ALT + space "));
    }

    [Fact]
    public void Set_TakesTheHotkeyFromAnotherAction()
    {
        var settings = new AppSettings();

        var after = HotkeyMap.Set(settings, HotkeyAction.Next, settings.HotkeyPlayPause);

        Assert.Equal("Ctrl+Alt+Space", after.HotkeyNext);
        Assert.Equal("", after.HotkeyPlayPause);
    }

    [Fact]
    public void Set_EmptyRemovesTheHotkey()
    {
        var after = HotkeyMap.Set(new AppSettings(), HotkeyAction.VolumeUp, "");

        Assert.Equal("", after.HotkeyVolumeUp);
        Assert.DoesNotContain(HotkeyMap.Active(after), a => a.Action == HotkeyAction.VolumeUp);
    }

    [Fact]
    public void Active_DefaultsCoverEveryAction()
    {
        var active = HotkeyMap.Active(new AppSettings());

        Assert.Equal(HotkeyMap.Actions.Select(a => a.Action), active.Select(a => a.Action));
        Assert.Equal(active.Count, active.Select(a => a.Hotkey).Distinct().Count());
    }

    [Fact]
    public void Active_IsEmptyWhenTurnedOff()
    {
        Assert.Empty(HotkeyMap.Active(new AppSettings { HotkeysEnabled = false }));
    }

    // Файл настроек могли поправить руками: мусор и повтор не должны дойти до Windows.
    [Fact]
    public void Active_SkipsBrokenAndRepeated()
    {
        var settings = new AppSettings { HotkeyNext = "что-то", HotkeyPrevious = "Ctrl+Alt+Space" };

        var active = HotkeyMap.Active(settings);

        Assert.DoesNotContain(active, a => a.Action is HotkeyAction.Next or HotkeyAction.Previous);
        Assert.Contains(active, a => a.Action == HotkeyAction.PlayPause);
    }
}

public sealed class SleepTimerTests
{
    private static readonly DateTime Start = new(2026, 11, 9, 22, 0, 0);

    [Fact]
    public void Minutes_AreDueOnceAfterTheTime()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Minutes15, Start, "a");

        Assert.False(timer.Due(Start.AddMinutes(14), "b"));
        Assert.True(timer.Due(Start.AddMinutes(15), "b"));
        Assert.Equal(SleepChoice.Off, timer.Choice);
        Assert.False(timer.Due(Start.AddMinutes(16), "b"));
    }

    [Fact]
    public void Remaining_CountsDownAndIsNullWithoutTime()
    {
        var timer = new SleepTimer();
        Assert.Null(timer.Remaining(Start));

        timer.Set(SleepChoice.Minutes30, Start, "a");
        Assert.Equal(TimeSpan.FromMinutes(20), timer.Remaining(Start.AddMinutes(10)));

        timer.Set(SleepChoice.EndOfTrack, Start, "a");
        Assert.Null(timer.Remaining(Start));
    }

    [Fact]
    public void EndOfTrack_IsDueWhenTheSongChanges()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.EndOfTrack, Start, "a");

        Assert.False(timer.Due(Start.AddHours(2), "a"));
        Assert.True(timer.Due(Start.AddHours(2), "b"));
        Assert.Equal(SleepChoice.Off, timer.Choice);
    }

    // Таймер включили до первой песни: ждёт конца той, что заиграет первой.
    [Fact]
    public void EndOfTrack_WithoutSong_WaitsForTheFirstOne()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.EndOfTrack, Start, "");

        Assert.False(timer.Due(Start, ""));
        Assert.False(timer.Due(Start, "a"));
        Assert.True(timer.Due(Start, "b"));
    }

    [Fact]
    public void Set_RaisesChanged()
    {
        var timer = new SleepTimer();
        var raised = 0;
        timer.Changed += (_, _) => raised++;

        timer.Set(SleepChoice.Minutes60, Start, "a");
        timer.Due(Start.AddHours(1), "a");

        Assert.Equal(2, raised);
    }
}
