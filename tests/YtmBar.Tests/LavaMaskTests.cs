using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class LavaMaskTests
{
    [Fact]
    public void Mask_KeepsMiddle_AtAlpha_AndCutsCorners()
    {
        var mask = LavaMask.Build(80, 50, 0.7, 10);

        Assert.Equal(0.7f, mask[25 * 80 + 40], 3);
        Assert.Equal(0f, mask[0], 3);
        Assert.Equal(0f, mask[80 - 1], 3);
        Assert.Equal(0f, mask[49 * 80], 3);
        // Край посередине стороны не срезан: срезаются только углы.
        Assert.Equal(0.7f, mask[25 * 80], 3);
    }

    [Fact]
    public void Apply_ScalesColorAndAlphaTogether()
    {
        int[] pixels = [unchecked((int)0xFF804020), unchecked((int)0xFF804020)];

        LavaMask.Apply(pixels, [0.5f, 1f]);

        Assert.Equal(unchecked((int)0x80402010), pixels[0]);
        Assert.Equal(unchecked((int)0xFF804020), pixels[1]);
    }
}
