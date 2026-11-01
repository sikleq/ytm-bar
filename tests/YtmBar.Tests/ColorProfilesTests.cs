using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class ColorProfilesTests
{
    [Fact]
    public void Add_AppendsProfile() =>
        Assert.Equal("FF0000;00FF00,0000FF", ColorProfiles.Add("FF0000", "00FF00,0000FF"));

    [Fact]
    public void Add_KeepsList_WhenFull()
    {
        const string full = "111111;222222;333333;444444;555555";

        Assert.Equal(full, ColorProfiles.Add(full, "666666"));
    }

    [Fact]
    public void Add_KeepsList_WhenSameProfileExists() =>
        Assert.Equal("FF0000;00FF00", ColorProfiles.Add("FF0000;00FF00", "00FF00"));

    [Fact]
    public void Remove_DropsOnlyThatProfile() =>
        Assert.Equal("111111;333333", ColorProfiles.Remove("111111;222222;333333", 1));

    [Fact]
    public void Parse_SkipsBroken_AndCapsAtFive() =>
        Assert.Equal(5, ColorProfiles.Parse("xx;111111;222222;333333;444444;555555;666666").Count);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(6, 0)]
    [InlineData(56, 50)]
    [InlineData(106, 100)]
    [InlineData(500, 100)]
    public void SeekPosition_FollowsThumbCenter(double x, double expected) =>
        Assert.Equal(expected, SeekPosition.ValueAt(x, 112, 12, 100), 3);

    [Theory]
    [InlineData(50, 200, 0.25)]
    [InlineData(300, 200, 1)]
    [InlineData(10, 0, 0)]
    public void SeekPosition_Fraction_StaysInRange(int position, int duration, double expected) =>
        Assert.Equal(expected, SeekPosition.Fraction(position, duration), 3);

    [Theory]
    [InlineData(100, 1, 0, 103)]
    [InlineData(100, -1, 0, 97)]
    [InlineData(100, 1, 10, 106)]
    [InlineData(2, -1, 0, 0)]
    [InlineData(199, 1, 0, 199)]
    public void HoldSeek_MovesAndStaysInsideSong(int position, int direction, int tick, int expected) =>
        Assert.Equal(expected, HoldSeek.Next(position, direction, tick, 200));

    [Fact]
    public void ShareLink_PointsToTheSong() =>
        Assert.Equal("https://music.youtube.com/watch?v=4NRXx6U8ABQ", YtmUrls.ShareLink("4NRXx6U8ABQ"));

    [Theory]
    [InlineData("")]
    [InlineData("bad id")]
    [InlineData("4NRXx6U8ABQ&list=x")]
    public void ShareLink_IsNull_ForBadId(string id) => Assert.Null(YtmUrls.ShareLink(id));

    [Fact]
    public void LavaSwing_ReturnsToStart_AfterFullPeriod()
    {
        var swing = new LavaSwing(TimeSpan.FromSeconds(10), 0.2, 0.4);

        Assert.Equal(0.2, swing.At(TimeSpan.Zero), 6);
        Assert.Equal(0.4, swing.At(TimeSpan.FromSeconds(5)), 6);
        Assert.Equal(0.2, swing.At(TimeSpan.FromSeconds(10)), 6);
    }

    [Fact]
    public void LavaBlobs_EachHaveWidthAndTilt()
    {
        Assert.Equal(LavaLamp.Paths.Count, LavaLamp.Widths.Count);
        Assert.Equal(LavaLamp.Paths.Count, LavaLamp.Tilts.Count);
    }

    [Fact]
    public void SeekPosition_IsZero_WhenTrackHasNoWidth() =>
        Assert.Equal(0, SeekPosition.ValueAt(5, 10, 12, 100));
}
