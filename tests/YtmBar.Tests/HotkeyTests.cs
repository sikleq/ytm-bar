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

    // После установки сочетания есть у пяти главных действий; остальные человек назначает сам.
    [Fact]
    public void Active_DefaultsCoverTheMainFive()
    {
        var active = HotkeyMap.Active(new AppSettings());

        Assert.Equal([HotkeyAction.PlayPause, HotkeyAction.Next, HotkeyAction.Previous, HotkeyAction.VolumeUp, HotkeyAction.VolumeDown],
            active.Select(a => a.Action).Order());
        Assert.Equal(active.Count, active.Select(a => a.Hotkey).Distinct().Count());
    }

    [Fact]
    public void Set_StoresNewActionsAndTakesFromOldOnes()
    {
        var settings = HotkeyMap.Set(new AppSettings(), HotkeyAction.Mute, "ctrl+alt+m");
        settings = HotkeyMap.Set(settings, HotkeyAction.Like, "Ctrl+Alt+Space");

        Assert.Equal("Ctrl+Alt+M", HotkeyMap.Get(settings, HotkeyAction.Mute));
        Assert.Equal("Ctrl+Alt+Space", HotkeyMap.Get(settings, HotkeyAction.Like));
        Assert.Equal("", settings.HotkeyPlayPause);
        Assert.Equal("Mute=Ctrl+Alt+M;Like=Ctrl+Alt+Space", settings.HotkeysMore);
        Assert.Contains(HotkeyMap.Active(settings), a => a.Action == HotkeyAction.Mute);

        var cleared = HotkeyMap.Set(settings, HotkeyAction.Mute, "");
        Assert.Equal("Like=Ctrl+Alt+Space", cleared.HotkeysMore);
    }

    [Fact]
    public void More_SkipsGarbageFromAHandEditedFile()
    {
        var settings = new AppSettings { HotkeysMore = "Mute=что-то;Nope=Ctrl+Alt+N;;Like=Ctrl+Alt+L;99=Ctrl+Alt+9" };

        Assert.Equal("", HotkeyMap.Get(settings, HotkeyAction.Mute));
        Assert.Equal("Ctrl+Alt+L", HotkeyMap.Get(settings, HotkeyAction.Like));
    }

    [Fact]
    public void Reset_BringsBackDefaultsAndSteps()
    {
        var changed = HotkeyMap.Set(new AppSettings { HotkeyVolumeStep = 12, HotkeySeekStep = 30 }, HotkeyAction.Mute, "Ctrl+Alt+M");
        changed = HotkeyMap.Set(changed, HotkeyAction.Next, "");

        var reset = HotkeyMap.Reset(changed);

        Assert.Equal(new AppSettings().HotkeyNext, reset.HotkeyNext);
        Assert.Equal("", reset.HotkeysMore);
        Assert.Equal(HotkeyMap.VolumeStep, reset.HotkeyVolumeStep);
        Assert.Equal(10, reset.HotkeySeekStep);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(7, 7)]
    [InlineData(99, 20)]
    public void VolumeStep_StaysInBounds(int saved, int expected) =>
        Assert.Equal(expected, HotkeyMap.VolumeStepOf(new AppSettings { HotkeyVolumeStep = saved }));

    // Номер действия — id сочетания в Windows: у каждого свой, и все действия есть во вкладке.
    [Fact]
    public void Actions_ListEveryActionOnce() =>
        Assert.Equal(Enum.GetValues<HotkeyAction>().Order(), HotkeyMap.Actions.Select(a => a.Action).Order());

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
    // «До конца песни» и «Показать клип»: у клипа другой videoId, песня та же (29.12.2026: пауза срабатывала сразу).
    [Fact]
    public void Tracks_ClipOfTheSameSong_IsNotCounted()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Tracks, 1, Start, "a");

        Assert.False(timer.Due(Start, new SeenSong("a", "Песня", "Группа")));
        Assert.False(timer.Due(Start, new SeenSong("clip", "Песня", "Группа")));
        Assert.True(timer.Due(Start, new SeenSong("b", "Другая", "Группа")));
    }

    // Клип часто назван иначе: «Freeze» и «Jimmy Sax - Freeze (Official Video)». Пару подсказывает строка очереди.
    [Fact]
    public void Tracks_ClipWithAnotherTitle_IsNotCounted()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Tracks, 1, Start, "a");

        Assert.False(timer.Due(Start, new SeenSong("clip", "Группа - Песня (Official Video)", "Канал", PairVideoId: "a")));
        Assert.True(timer.Due(Start, new SeenSong("b", "Другая", "Группа", PairVideoId: "b2")));
    }

    // Номер новый, а название ещё прошлое: песня всё равно засчитывается.
    [Fact]
    public void Tracks_SongWithLateTitle_IsCounted()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Tracks, 1, Start, "a");
        var song = PlayerState.Empty with { VideoId = "a", Title = "Песня", Artist = "Группа" };

        Assert.False(timer.Due(Start, SeenSong.Of(song)));
        Assert.True(timer.Due(Start, SeenSong.Of(song with { VideoId = "b", TitleLate = true })));
    }

    private static readonly DateTime Start = new(2026, 11, 9, 22, 0, 0);

    [Fact]
    public void Minutes_AreDueOnceAfterTheTime()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Minutes, 15, Start, "a");

        Assert.False(timer.Due(Start.AddMinutes(14), "b"));
        Assert.True(timer.Due(Start.AddMinutes(15), "b"));
        Assert.Equal(SleepChoice.Off, timer.Choice);
        Assert.False(timer.Due(Start.AddMinutes(16), "b"));
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(95, 95)]
    [InlineData(100000, SleepTimer.MaxMinutes)]
    public void Minutes_AnyNumberWithinBounds(int asked, int expected)
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Minutes, asked, Start, "a");

        Assert.Equal(expected, timer.Amount);
        Assert.Equal(TimeSpan.FromMinutes(expected), timer.Remaining(Start));
    }

    [Fact]
    public void Remaining_CountsDownAndIsNullWithoutTime()
    {
        var timer = new SleepTimer();
        Assert.Null(timer.Remaining(Start));

        timer.Set(SleepChoice.Minutes, 30, Start, "a");
        Assert.Equal(TimeSpan.FromMinutes(20), timer.Remaining(Start.AddMinutes(10)));

        timer.Set(SleepChoice.Tracks, 1, Start, "a");
        Assert.Null(timer.Remaining(Start));
    }

    [Fact]
    public void OneTrack_IsDueWhenTheSongChanges()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Tracks, 1, Start, "a");

        Assert.False(timer.Due(Start.AddHours(2), "a"));
        Assert.True(timer.Due(Start.AddHours(2), "b"));
        Assert.Equal(SleepChoice.Off, timer.Choice);
    }

    [Fact]
    public void Tracks_CountEverySongChange()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Tracks, 3, Start, "a");

        Assert.False(timer.Due(Start, "b"));
        Assert.Equal(2, timer.TracksLeft);
        Assert.False(timer.Due(Start, "b"));
        Assert.False(timer.Due(Start, "c"));
        Assert.True(timer.Due(Start, "d"));
    }

    // Таймер включили до первой песни: ждёт конца той, что заиграет первой.
    [Fact]
    public void Tracks_WithoutSong_WaitForTheFirstOne()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Tracks, 1, Start, "");

        Assert.False(timer.Due(Start, ""));
        Assert.False(timer.Due(Start, "a"));
        Assert.True(timer.Due(Start, "b"));
    }

    [Fact]
    public void Fade_LowersOnlyInTheLastSeconds()
    {
        var timer = new SleepTimer();
        timer.Set(SleepChoice.Minutes, 10, Start, "a");

        Assert.Equal(1, timer.FadeShare(Start.AddMinutes(9), 15));
        Assert.Equal(0.5, timer.FadeShare(Start.AddMinutes(10).AddSeconds(-7.5), 15), 3);
        Assert.Equal(0.5, timer.FadeShare(Start.AddMinutes(10).AddSeconds(-30), 60), 3);
        timer.Set(SleepChoice.Tracks, 1, Start, "a");
        Assert.Equal(1, timer.FadeShare(Start, 15));
    }

    [Fact]
    public void Set_RaisesChanged()
    {
        var timer = new SleepTimer();
        var raised = 0;
        timer.Changed += (_, _) => raised++;

        timer.Set(SleepChoice.Minutes, 60, Start, "a");
        timer.Due(Start.AddHours(1), "a");

        Assert.Equal(2, raised);
    }
}
