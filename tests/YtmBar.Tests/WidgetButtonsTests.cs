using YtmBar.Core;
using static YtmBar.Core.WidgetButtons;

namespace YtmBar.Tests;

public sealed class WidgetButtonsTests
{
    private const string Sep = ButtonLayout.Separator;
    private const int Hidden = ButtonLayout.Hidden;

    [Fact]
    public void Default_IsTheOldWidget()
    {
        var layout = WidgetButtons.Default;

        Assert.Equal([Previous, Play, Next], layout.In(MainZone));
        Assert.Equal([Like, Sep, Mix, Clip, Copy, History, Sep, Dislike], layout.In(HoverZone));
        Assert.Empty(layout.HiddenButtons);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("a;b;c")]
    public void Parse_BrokenText_GivesDefault(string? text) => Assert.Equal(DefaultText, Parse(text).Format());

    [Fact]
    public void Parse_DropsUnknownDuplicatesAndLooseSeparators()
    {
        var layout = Parse("|,like,|,|,rocket,like,mix,|;play,mix,next,|");

        Assert.Equal([Like, Sep, Mix], layout.In(HoverZone));
        Assert.Equal([Play, Next], layout.In(MainZone));
    }

    [Fact]
    public void FormatThenParse_KeepsLayout() =>
        Assert.Equal("mix,|,clip;next,play", Parse(Parse("mix,|,clip;next,play").Format()).Format());

    [Fact]
    public void EverythingHidden_StaysHidden()
    {
        var layout = Parse(";");

        Assert.Empty(layout.In(MainZone));
        Assert.Empty(layout.In(HoverZone));
        Assert.Equal(Set.All, layout.HiddenButtons);
    }

    [Fact]
    public void Move_WithinZone_Reorders() =>
        Assert.Equal([Play, Next, Previous], Parse(";previous,play,next").Move(Previous, MainZone, 0, MainZone, 3).In(MainZone));

    [Fact]
    public void Move_ToHidden_RemovesButton()
    {
        var moved = WidgetButtons.Default.Move(Clip, HoverZone, 3, Hidden, 0);

        Assert.DoesNotContain(Clip, moved.In(HoverZone));
        Assert.Contains(Clip, moved.HiddenButtons);
    }

    [Fact]
    public void Move_FromHidden_PutsButtonBack() =>
        Assert.Equal([Copy, Play], Parse("like;play").Move(Copy, Hidden, 0, MainZone, 0).In(MainZone));

    [Fact]
    public void Move_SeparatorFromHidden_AddsNewOne() =>
        Assert.Equal([Like, Sep, Mix], Parse("like,mix;play").Move(Sep, Hidden, 0, HoverZone, 1).In(HoverZone));

    [Fact]
    public void Move_BetweenZones_Works()
    {
        var moved = WidgetButtons.Default.Move(Like, HoverZone, 0, MainZone, 1);

        Assert.Equal([Previous, Like, Play, Next], moved.In(MainZone));
        Assert.Equal(Mix, moved.In(HoverZone)[0]);
    }

    [Fact]
    public void Move_StaleIndex_ChangesNothing() =>
        Assert.Equal(DefaultText, WidgetButtons.Default.Move(Like, HoverZone, 5, MainZone, 0).Format());

    [Fact]
    public void Move_HiddenButtonThatIsShown_ChangesNothing() =>
        Assert.Equal(DefaultText, WidgetButtons.Default.Move(Like, Hidden, 0, MainZone, 0).Format());

    [Theory]
    [InlineData(WidgetButtons.DefaultText, "widget", 2)]
    [InlineData(FlyoutButtons.DefaultText, "flyout", 4)]
    [InlineData(PageButtons.DefaultText, "page", 4)]
    public void Defaults_AreTidyAndUseEveryButton(string text, string place, int zones)
    {
        var set = place switch { "widget" => WidgetButtons.Set, "flyout" => FlyoutButtons.Set, _ => PageButtons.Set };

        var layout = ButtonLayout.Parse(set, text);

        Assert.Equal(text, layout.Format());
        Assert.Equal(zones, layout.Zones.Count);
        Assert.Empty(layout.HiddenButtons);
    }

    [Fact]
    public void Flyout_WrongZoneCount_GivesDefault() =>
        Assert.Equal(FlyoutButtons.DefaultText, FlyoutButtons.Parse("like;play").Format());

    [Fact]
    public void Settings_KeepButtonLayouts()
    {
        var path = Path.Combine(Path.GetTempPath(), "ytmbar-tests", Guid.NewGuid() + ".json");
        var store = new SettingsStore(path);

        store.Save(new AppSettings { WidgetButtons = "mix;play", FlyoutButtons = ";;play;", PageButtons = "mix;;;", FlyoutChips = false });
        var loaded = store.Load();

        Assert.Equal("mix;play", loaded.WidgetButtons);
        Assert.Equal(";;play;", loaded.FlyoutButtons);
        Assert.Equal("mix;;;", loaded.PageButtons);
        Assert.False(loaded.FlyoutChips);
    }
}

public sealed class BarsOptionsTests
{
    [Fact]
    public void Default_IsTheOldLook()
    {
        var options = BarsOptions.Default;

        Assert.Equal(3, options.BarWidth);
        Assert.Equal(2, options.Gap);
        Assert.Equal(1, options.Gain);
        Assert.True(options.Peaks);
        Assert.True(options.Glow);
    }

    [Fact]
    public void Thickness_ChangesBarWidth()
    {
        Assert.Equal(2, BarsOptions.From(new AppSettings { BarsThickness = BarsThickness.Thin }).BarWidth);
        Assert.Equal(4, BarsOptions.From(new AppSettings { BarsThickness = BarsThickness.Thick }).BarWidth);
    }

    [Fact]
    public void Amplify_NeverGoesPastCeiling()
    {
        var high = BarsOptions.From(new AppSettings { BarsSensitivity = BarsSensitivity.High });
        var low = BarsOptions.From(new AppSettings { BarsSensitivity = BarsSensitivity.Low });

        Assert.Equal(1, high.Amplify(0.9));
        Assert.True(high.Amplify(0.5) > 0.5);
        Assert.True(low.Amplify(0.5) < 0.5);
        Assert.Equal(0, low.Amplify(0));
    }
}
