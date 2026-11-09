using YtmBar.Core;
using static YtmBar.Core.ButtonLayout;

namespace YtmBar.Tests;

// Конструктор «ряды и ячейки» всплывающего плеера (09.11.2026).
public sealed class FlyoutRowsTests
{
    [Fact]
    public void Rows_AnyCountFromOneToMax_IsKept()
    {
        Assert.Equal("play", FlyoutButtons.Parse("play").Format());
        Assert.Equal("cover;title;play", FlyoutButtons.Parse("cover;title;play").Format());
        var tooMany = string.Join(';', Enumerable.Repeat("", MaxRows + 1));
        Assert.Equal(FlyoutButtons.DefaultText, FlyoutButtons.Parse(tooMany).Format());
    }

    [Fact]
    public void Spacers_RepeatButCollapseWhenAdjacent()
    {
        Assert.Equal("~,play,~,next", FlyoutButtons.Parse("~,~,play,~,next").Format());
        // В виджете растяжек нет: там части фиксированные.
        Assert.Equal("like;previous,play,next", WidgetButtons.Parse("~,like;previous,play,next").Format());
    }

    [Fact]
    public void SpacerFromShelf_CanBeAddedManyTimes()
    {
        var layout = FlyoutButtons.Parse("play");

        var moved = layout.Move(Spacer, Hidden, 0, 0, 0).Move(Spacer, Hidden, 0, 0, 2);

        Assert.Equal("~,play,~", moved.Format());
    }

    [Fact]
    public void AddAndRemoveRow_MoveButtonsToTheShelf()
    {
        var layout = FlyoutButtons.Parse("cover,title;play");

        var added = layout.AddRow();
        var removed = layout.RemoveRow(1);

        Assert.Equal("cover,title;play;", added.Format());
        Assert.Equal("cover,title", removed.Format());
        Assert.Contains(FlyoutButtons.Play, removed.HiddenButtons);
        Assert.Equal("play", FlyoutButtons.Parse("play").RemoveRow(0).Format());
    }

    [Fact]
    public void Default_LooksLikeThePlayerBeforeTheBuilder()
    {
        var layout = FlyoutButtons.Parse(FlyoutButtons.DefaultText);

        Assert.Empty(layout.HiddenButtons);
        Assert.Equal((3, 7), FlyoutButtons.PillRange(layout.Zones[2]));
    }

    [Fact]
    public void Migration_KeepsOldZonesAndSwitchedOffRows()
    {
        var old = new AppSettings { FlyoutButtons = "like;volume;play,next;open", FlyoutSeek = false, FlyoutChips = true };

        var rows = FlyoutButtons.From(old).Format();

        Assert.Equal("cover,title,like;volume,~,play,next,~,open;chips", rows);
    }

    [Fact]
    public void Migration_NotNeededOnceRowsAreSaved() =>
        Assert.Equal("play", FlyoutButtons.From(new AppSettings { FlyoutRows = "play", FlyoutSeek = false }).Format());

    [Fact]
    public void Migration_FreshSettings_GiveTheDefault() =>
        Assert.Equal(FlyoutButtons.DefaultText, FlyoutButtons.From(new AppSettings()).Format());

    [Theory]
    [InlineData("play", 0, 0)]
    [InlineData("cover,shuffle,play,next,|,open", 1, 3)]
    [InlineData("title,previous,play", 1, 2)]
    public void Pill_GathersButtonsAroundPlay(string row, int start, int end) =>
        Assert.Equal((start, end), FlyoutButtons.PillRange(row.Split(',')));

    [Fact]
    public void Pill_NoPlay_NoPill() => Assert.Null(FlyoutButtons.PillRange(["like", "next"]));

    [Theory]
    [InlineData("cover", true)]
    [InlineData("~,cover,~", true)]
    [InlineData("cover,title", false)]
    public void BigCover_OnlyWhenAlone(string row, bool big) => Assert.Equal(big, FlyoutButtons.IsBigCover(row.Split(',')));

    [Fact]
    public void EverythingOnTheShelf_StaysHiddenAfterSaveAndLoad()
    {
        // Arrange: один ряд с одной кнопкой, её уносят на полку.
        var empty = FlyoutButtons.Parse("play").Move("play", 0, 0, Hidden, 0);

        // Act: сохранить в настройки и прочитать, как при следующем запуске.
        var saved = empty.Format();
        var loaded = FlyoutButtons.From(new AppSettings { FlyoutRows = saved, FlyoutButtons = "like;play;;open" });

        // Assert
        Assert.Equal(EmptyRow, saved);
        Assert.Equal([[]], loaded.Zones);
        Assert.Equal(FlyoutButtons.Set.All.Count, loaded.HiddenButtons.Count);
    }

    [Theory]
    [InlineData("a;b")]
    [InlineData("cover;nonsense")]
    public void Parse_ForeignRow_GivesDefault(string text) =>
        Assert.Equal(FlyoutButtons.DefaultText, FlyoutButtons.Parse(text).Format());

    [Fact]
    public void Parse_EmptyRowsBetweenParts_AreKept() =>
        Assert.Equal("cover;;play", FlyoutButtons.Parse("cover;;play").Format());

    [Fact]
    public void AddRow_AtMax_DoesNothing()
    {
        var full = FlyoutButtons.Parse(string.Join(';', Enumerable.Repeat("", MaxRows)));

        Assert.Same(full, full.AddRow());
        Assert.Same(full, full.RemoveRow(MaxRows));
    }
}
