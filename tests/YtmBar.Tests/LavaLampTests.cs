using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class LavaLampTests
{
    private static readonly LavaColors Colors = LavaPalettes.Preset(LavaPalette.Classic);

    // Лампа работает часами: капли не должны уйти за крышку или под дно, а числа — сломаться.
    [Fact]
    public void Blobs_StayInsideTheLamp_ForHours()
    {
        var lamp = new LavaSim(200);

        for (var minute = 0; minute < 180; minute++)
        {
            lamp.Step(60);
            foreach (var blob in lamp.Blobs)
            {
                Assert.True(double.IsFinite(blob.Top));
                Assert.InRange(blob.Top, -2, LavaSim.Height + blob.Radius);
            }
        }
    }

    // Лампа живёт: за две минуты хотя бы одна капля отрывается от дна и поднимается выше середины.
    [Fact]
    public void Blobs_RiseAndFall()
    {
        var lamp = new LavaSim(200);
        var rose = false;
        var fellBack = false;

        for (var i = 0; i < 2400; i++)
        {
            lamp.Step(0.05);
            if (lamp.Blobs.Any(b => b.Top < LavaSim.Height / 2))
                rose = true;
            if (rose && lamp.Blobs.Any(b => !b.Rising && b.Top > LavaSim.Height - 2))
                fellBack = true;
        }

        Assert.True(rose);
        Assert.True(fellBack);
    }

    // Под полосками визуализатора шарики подпрыгивают под бас: с басом за ту же секунду они выше, чем без него.
    [Fact]
    public void Beat_LiftsBlobs()
    {
        var calm = new LavaSim(64, seed: 5);
        var loud = new LavaSim(64, seed: 5);
        calm.Step(30);
        loud.Step(30);

        calm.Step(1);
        loud.Step(1, beat: 1);

        Assert.True(loud.Blobs.Average(b => b.Top) < calm.Blobs.Average(b => b.Top) - 2);
    }

    // После баса капли не улетают: тишина, и они снова внутри лампы.
    [Fact]
    public void Beat_KeepsBlobsInsideTheLamp()
    {
        var lamp = new LavaSim(104, seed: 5);
        for (var i = 0; i < 600; i++)
            lamp.Step(0.05, beat: i % 10 < 3 ? 1 : 0);

        Assert.All(lamp.Blobs, b => Assert.InRange(b.Top, -2, LavaSim.Height + b.Radius));
    }

    // 11.11.2026 капля висела под крышкой 12 с, и движение на панели было почти не видно: теперь не дольше 8 с за 10 минут,
    // и каждая капля поднимается хотя бы раз в минуту.
    [Theory]
    [InlineData(64)]
    [InlineData(320)]
    public void Blob_DoesNotHangUnderTheLid(double width)
    {
        var lamp = new LavaSim(width);
        var underLid = new double[lamp.Blobs.Count];
        var longest = 0.0;
        var trips = new int[lamp.Blobs.Count];
        const double dt = 1.0 / 24;
        for (var t = 0.0; t < 600; t += dt)
        {
            lamp.Step(dt);
            for (var i = 0; i < lamp.Blobs.Count; i++)
            {
                var b = lamp.Blobs[i];
                var atLid = b.Top < b.Radius * 0.8 + 6;
                if (atLid && underLid[i] == 0)
                    trips[i]++;
                underLid[i] = atLid ? underLid[i] + dt : 0;
                longest = Math.Max(longest, underLid[i]);
            }
        }

        Assert.True(longest < 8, $"под крышкой {longest:0.0} с");
        Assert.All(trips, n => Assert.True(n >= 10, $"подъёмов за 10 минут: {n}"));
    }

    // Вид блоков создаётся заново на каждой песне: та же лампа с тем же зерном рисует то же самое.
    [Fact]
    public void SameSeed_DrawsTheSamePicture()
    {
        var a = new LavaSim(200);
        var b = new LavaSim(200);
        a.Step(30);
        b.Step(30);
        var first = new int[400 * 80];
        var second = new int[400 * 80];

        a.Render(first, 400, 80, Colors);
        b.Render(second, 400, 80, Colors);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Picture_IsOpaque_AndUsesTheLampColors()
    {
        var lamp = new LavaSim(104);
        lamp.Step(20);
        var pixels = new int[208 * 80];

        lamp.Render(pixels, 208, 80, Colors);

        Assert.All(pixels, p => Assert.Equal(0xFF, (p >> 24) & 0xFF));
        // Верх — фон: тёмный, как задан; внизу лежит воск — светлее.
        var top = pixels[100];
        var bottom = pixels[79 * 208 + 100];
        Assert.True(Brightness(top) < Brightness(bottom));
    }

    // Вокруг шаров нет ореола: жидкость рядом с воском не зависит от цвета воска (11.11.2026 владелец увидел лишний слой свечения).
    [Fact]
    public void Liquid_NextToWax_HasNoGlow()
    {
        var lamp = new LavaSim(200);
        lamp.Step(60);
        var red = new int[400 * 80];
        var green = new int[400 * 80];
        var colors = LavaPalettes.Preset(LavaPalette.Classic);

        lamp.Render(red, 400, 80, colors with { Wax = new Rgb(255, 0, 0), WaxCool = new Rgb(200, 0, 0) });
        lamp.Render(green, 400, 80, colors with { Wax = new Rgb(0, 255, 0), WaxCool = new Rgb(0, 200, 0) });

        var nearWax = 0;
        for (var i = 0; i < red.Length; i++)
        {
            var wax = lamp.WaxAt(i);
            if (wax is > 0.3 and < 0.85)
            {
                nearWax++;
                Assert.Equal(red[i], green[i]);
            }
        }
        Assert.True(nearWax > 100);
    }

    [Fact]
    public void Render_RejectsTooSmallBuffer() =>
        Assert.Throws<ArgumentException>(() => new LavaSim(200).Render(new int[10], 400, 80, Colors));

    [Theory]
    [InlineData(64, 2)]
    [InlineData(164, 4)]
    [InlineData(200, 5)]
    public void WiderLamp_HasMoreBlobs(double width, int blobs) => Assert.Equal(blobs, new LavaSim(width).Blobs.Count);

    [Fact]
    public void Custom_UsesOwnColors_AndDarkerWaxForCooled()
    {
        var settings = new AppSettings { LavaPalette = LavaPalette.Custom, LavaWax = "FF0000", LavaLiquid = "00FF00", LavaBackground = "000010" };

        var colors = LavaPalettes.For(settings, []);

        Assert.Equal(new Rgb(0xFF, 0, 0), colors.Wax);
        Assert.Equal(new Rgb(0, 0xFF, 0), colors.Liquid);
        Assert.Equal(new Rgb(0, 0, 0x10), colors.Background);
        Assert.True(colors.WaxCool.R < colors.Wax.R);
    }

    // Файл настроек могли поправить руками: мусор вместо цвета даёт цвета наброска, а не чёрную лампу.
    [Fact]
    public void Custom_WithBrokenColors_FallsBack()
    {
        var settings = new AppSettings { LavaPalette = LavaPalette.Custom, LavaWax = "мусор", LavaLiquid = "", LavaBackground = "zz" };

        var colors = LavaPalettes.For(settings, []);

        Assert.Equal(LavaPalettes.FromCover([]).Wax, colors.Wax);
        Assert.Equal(LavaPalettes.FromCover([]).Liquid, colors.Liquid);
        Assert.Equal(LavaPalettes.Deep(colors.Liquid), colors.Background);
    }

    [Fact]
    public void Cover_TakesWaterFromTheMainColor()
    {
        Rgb blue = new(10, 20, 200), orange = new(250, 140, 20), pink = new(250, 80, 150);

        var colors = LavaPalettes.FromCover([blue, orange, pink]);

        Assert.Equal(blue, colors.Liquid);
        Assert.Equal(orange, colors.Wax);
        Assert.Equal(pink, colors.WaxCool);
    }

    [Fact]
    public void Cover_WithOneColor_StillHasLighterWax()
    {
        var colors = LavaPalettes.FromCover([new Rgb(40, 40, 120)]);

        Assert.True(colors.Wax.R > colors.Liquid.R && colors.Wax.B > colors.Liquid.B);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(0, LavaPalettes.MinSpeed)]
    [InlineData(10, LavaPalettes.MaxSpeed)]
    [InlineData(double.NaN, 1)]
    public void Speed_StaysInRange(double saved, double expected) =>
        Assert.Equal(expected, LavaPalettes.Speed(new AppSettings { LavaSpeed = saved }));

    [Fact]
    public void Mix_GoesFromOldToNewColors()
    {
        var from = LavaPalettes.Preset(LavaPalette.Classic);
        var to = LavaPalettes.Preset(LavaPalette.Purple);

        Assert.Equal(from, LavaColors.Mix(from, to, 0));
        Assert.Equal(to, LavaColors.Mix(from, to, 1));
    }

    [Fact]
    public void EveryPalette_HasAName() =>
        Assert.Equal(Enum.GetValues<LavaPalette>(), LavaPalettes.Choices.Select(c => c.Palette));

    private static int Brightness(int pixel) => ((pixel >> 16) & 0xFF) + ((pixel >> 8) & 0xFF) + (pixel & 0xFF);
}
