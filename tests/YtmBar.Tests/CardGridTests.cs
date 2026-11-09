using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class CardGridTests
{
    [Fact]
    public void NarrowCards_StandInPairs()
    {
        var slots = CardGrid.Place([false, false, false, false]);

        Assert.Equal([new CardSlot(0, 0, 1), new CardSlot(0, 1, 1), new CardSlot(1, 0, 1), new CardSlot(1, 1, 1)], slots);
    }

    [Fact]
    public void WideCard_TakesTheRow_AndALonelyNarrowStretches()
    {
        var slots = CardGrid.Place([false, true, false]);

        Assert.Equal([new CardSlot(0, 0, 2), new CardSlot(1, 0, 2), new CardSlot(2, 0, 2)], slots);
    }

    [Fact]
    public void Empty_HasNoSlots() => Assert.Empty(CardGrid.Place([]));
}
