namespace YtmBar.Core;

/// <summary>
/// Цвет в пространстве Oklab (Björn Ottosson, 2020): расстояние между цветами близко к тому, как разницу видит глаз, а смена
/// яркости не сдвигает оттенок. L — яркость 0..1, A и B — ось красно-зелёная и жёлто-синяя.
/// </summary>
public readonly record struct Oklab(double L, double A, double B)
{
    public double Chroma => Math.Sqrt(A * A + B * B);

    public double DistanceTo(Oklab other)
    {
        var (dl, da, db) = (L - other.L, A - other.A, B - other.B);
        return Math.Sqrt(dl * dl + da * da + db * db);
    }

    public static Oklab From(Rgb color) => From(color.R, color.G, color.B);

    public static Oklab From(byte red, byte green, byte blue)
    {
        var (r, g, b) = (Linear(red), Linear(green), Linear(blue));
        var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return new Oklab(
            0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    /// <summary>Тот же оттенок и яркость с другой насыщенностью; что не помещается в экранные цвета, срезается по насыщенности.</summary>
    public Oklab WithChroma(double chroma)
    {
        var own = Chroma;
        if (own == 0)
            return this;
        var (low, high) = (0.0, chroma / own);
        if (Fits(high))
            return Scaled(high);
        for (var i = 0; i < GamutSteps; i++)
        {
            var middle = (low + high) / 2;
            if (Fits(middle))
                low = middle;
            else
                high = middle;
        }
        return Scaled(low);
    }

    public Rgb ToRgb()
    {
        var (r, g, b) = ToLinear();
        return new Rgb(Gamma(r), Gamma(g), Gamma(b));
    }

    private const int GamutSteps = 12;
    private const double GamutSlack = 0.0005;

    private Oklab Scaled(double factor) => this with { A = A * factor, B = B * factor };

    private bool Fits(double factor)
    {
        var (r, g, b) = Scaled(factor).ToLinear();
        return InRange(r) && InRange(g) && InRange(b);
    }

    private static bool InRange(double v) => v is >= -GamutSlack and <= 1 + GamutSlack;

    private (double R, double G, double B) ToLinear()
    {
        var l = Cube(L + 0.3963377774 * A + 0.2158037573 * B);
        var m = Cube(L - 0.1055613458 * A - 0.0638541728 * B);
        var s = Cube(L - 0.0894841775 * A - 1.2914855480 * B);
        return (4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s,
            -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s,
            -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s);
    }

    private static double Cube(double v) => v * v * v;

    private static double Linear(byte channel)
    {
        var v = channel / 255.0;
        return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
    }

    private static byte Gamma(double linear)
    {
        var v = Math.Clamp(linear, 0, 1);
        var encoded = v <= 0.0031308 ? v * 12.92 : 1.055 * Math.Pow(v, 1 / 2.4) - 0.055;
        return (byte)Math.Clamp(Math.Round(encoded * 255), 0, 255);
    }
}
