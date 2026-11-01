using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class ColorSpreadTests
{
    private static readonly Rgb Red = new(255, 0, 0);
    private static readonly Rgb Green = new(0, 255, 0);
    private static readonly Rgb Blue = new(0, 0, 255);

    [Fact]
    public void Parse_OldSettings_GivesEqualLengths()
    {
        var spread = ColorSpread.Parse("FF0000,00FF00,0000FF");

        Assert.Equal([33, 33, 34], spread.Lengths);
    }

    [Fact]
    public void FormatAndParse_KeepColorsAndLengths()
    {
        var spread = new ColorSpread([Red, Green, Blue], [20, 50, 30]);

        var read = ColorSpread.Parse(spread.Format());

        Assert.Equal("FF0000,00FF00,0000FF|20,50,30", spread.Format());
        Assert.Equal(spread.Colors, read.Colors);
        Assert.Equal(spread.Lengths, read.Lengths);
    }

    [Theory]
    [InlineData("FF0000,00FF00|50")]
    [InlineData("FF0000,00FF00|50,60")]
    [InlineData("FF0000,00FF00|99,1")]
    [InlineData("FF0000,00FF00|a,b")]
    public void Parse_BrokenLengths_GivesEqualLengths(string saved) =>
        Assert.Equal([50, 50], ColorSpread.Parse(saved).Lengths);

    [Fact]
    public void CoverColorsParse_IgnoresLengths() =>
        Assert.Equal([Red, Green], CoverColors.Parse("FF0000,00FF00|30,70"));

    [Fact]
    public void Stops_LongColorStaysPure()
    {
        var stops = new ColorSpread([Red, Green], [80, 20]).Stops();

        // Граница на 80%, перетекание 7% в каждую сторону.
        Assert.Equal(Red, stops[1].Color);
        Assert.Equal(0.73, stops[1].Offset, 3);
        Assert.Equal(Green, stops[2].Color);
        Assert.Equal(0.87, stops[2].Offset, 3);
    }

    [Fact]
    public void Stops_GoFromStartToEndInOrder()
    {
        var offsets = new ColorSpread([Red, Green, Blue], [5, 90, 5]).Stops().Select(s => s.Offset).ToList();

        Assert.Equal(0, offsets[0]);
        Assert.Equal(1, offsets[^1]);
        Assert.Equal(offsets.OrderBy(o => o), offsets);
    }

    [Fact]
    public void WithBoundary_MovesOnlyNeighbours()
    {
        var moved = new ColorSpread([Red, Green, Blue], [30, 30, 40]).WithBoundary(0, 50);

        Assert.Equal([50, 10, 40], moved.Lengths);
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(99, 55)]
    public void WithBoundary_KeepsMinimumLength(int percent, int expectedFirst)
    {
        var moved = new ColorSpread([Red, Green, Blue], [30, 30, 40]).WithBoundary(0, percent);

        Assert.Equal(expectedFirst, moved.Lengths[0]);
        Assert.Equal(100, moved.Lengths.Sum());
    }

    [Fact]
    public void MoveColor_TakesItsLengthAlong()
    {
        var moved = new ColorSpread([Red, Green, Blue], [20, 50, 30]).MoveColor(0, 2);

        Assert.Equal([Green, Blue, Red], moved.Colors);
        Assert.Equal([50, 30, 20], moved.Lengths);
    }

    [Fact]
    public void WithColor_TakesPlaceFromLongest()
    {
        var added = new ColorSpread([Red, Green], [80, 20]).WithColor(Blue);

        Assert.Equal([40, 20, 40], added.Lengths);
    }

    [Theory]
    [InlineData(1, new[] { 70, 30 })]
    [InlineData(0, new[] { 70, 30 })]
    [InlineData(2, new[] { 20, 80 })]
    public void WithoutColor_NeighbourTakesPlace(int index, int[] expected)
    {
        var removed = new ColorSpread([Red, Green, Blue], [20, 50, 30]).WithoutColor(index);

        Assert.Equal(expected, removed.Lengths);
    }

    [Fact]
    public void Profiles_KeepLengths()
    {
        var saved = ColorProfiles.Add("", "FF0000,00FF00|30,70");

        Assert.Equal([30, 70], ColorSpread.Parse(ColorProfiles.Parse(saved)[0]).Lengths);
    }
}
