using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class ReactionFlightTests
{
    private const double BlockHeightDip = 48;
    private const double IconDip = 30;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Flight_EndsInvisibleAboveTheBlock(bool liked)
    {
        var flight = ReactionFlight.For(liked);

        Assert.Equal(0, flight.Opacity[^1].Value);
        Assert.Equal(ReactionFlight.DurationMs, flight.Opacity[^1].Ms);
        // Низ значка выше верхнего края блока: он улетел, а не погас на месте.
        Assert.True(-flight.Y[^1].Value - IconDip / 2 * flight.Scale[^1].Value > BlockHeightDip / 2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Flight_StaysInTheBlockUntilTakeoff(bool liked)
    {
        var flight = ReactionFlight.For(liked);

        Assert.All(flight.Y.Where(f => f.Ms <= ReactionFlight.TakeoffMs), f => Assert.Equal(0, f.Value));
        // После отрыва значок ещё виден полностью: растворяется уже в полёте.
        Assert.Contains(flight.Opacity, f => f.Ms > ReactionFlight.TakeoffMs && f.Value == 1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Flight_FitsTheWindowAboveTheBlock(bool liked)
    {
        var flight = ReactionFlight.For(liked);
        var highest = flight.Y.Max(f => -f.Value) + IconDip / 2 * flight.Scale.Max(f => f.Value);

        Assert.True(highest <= BlockHeightDip / 2 + ReactionFlight.HeadroomDip);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Frames_GoForwardInTime(bool liked)
    {
        var flight = ReactionFlight.For(liked);

        foreach (var track in new[] { flight.Opacity, flight.Scale, flight.X, flight.Y })
        {
            Assert.Equal(0, track[0].Ms);
            Assert.Equal(track.OrderBy(f => f.Ms), track);
            Assert.True(track[^1].Ms <= ReactionFlight.DurationMs);
        }
    }
}
