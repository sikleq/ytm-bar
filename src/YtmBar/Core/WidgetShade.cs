namespace YtmBar.Core;

/// <summary>
/// Подложка под названием песни, когда под блоком лава: без неё имя исполнителя терялось на ярком воске (макеты 29.12.2026).
/// Не гуще, чем нужно цветам этой лампы, и в её оттенке: одинаковая чёрная подложка под любой лавой выглядела плашкой
/// </summary>
public static class WidgetShade
{
    /// <summary>Насколько видно имя исполнителя: 90 % цвета текста.</summary>
    public const byte ArtistAlpha = 0xE6;
    /// <summary>Контраст имени исполнителя: 4,5 по WCAG и запас на блик стекла.</summary>
    public const double Readable = 4.8;
    private const double Step = 0.02;
    // Дно, где песня ещё не прошла: притенено всегда, иначе залив того же воска на нём не виден.
    private const double FloorFull = 0.45;
    private const double FloorFullFrom = 0.7;
    // Фон лампы на тёмной панели бывает и светлым, поэтому подложка намного темнее его.
    private const double Tint = 0.3;
    private static readonly Rgb DarkPanel = new(0x20, 0x20, 0x20);
    private static readonly Rgb LightPanel = new(0xE6, 0xE6, 0xE6);

    /// <summary>Цвет подложки: под белым текстом — затемнённый фон лампы, под чёрным — белый.</summary>
    public static Rgb Color(LavaColors lamp, bool lightPanel)
    {
        if (lightPanel)
            return new Rgb(0xFF, 0xFF, 0xFF);
        var b = lamp.Background;
        return new Rgb((byte)(b.R * Tint), (byte)(b.G * Tint), (byte)(b.B * Tint));
    }

    /// <summary>Наименьшая непрозрачность подложки, с которой исполнитель читается на любом цвете этой лампы.</summary>
    /// <param name="lava">Насколько видна лава, 0..1 (<c>BlockLook.Lava</c>).</param>
    public static double Opacity(LavaColors lamp, double lava, bool lightPanel)
    {
        var shade = Color(lamp, lightPanel);
        for (var opacity = 0.0; opacity < 1; opacity += Step)
        {
            if (Worst(lamp, lava, lightPanel, shade, opacity) >= Readable)
                return opacity;
        }
        return 1;
    }

    /// <summary>Непрозрачность притенения дна у нижнего края блока.</summary>
    public static double Floor(double lava) => FloorFull * Math.Clamp(lava / FloorFullFrom, 0, 1);

    private static double Worst(LavaColors lamp, double lava, bool lightPanel, Rgb shade, double opacity)
    {
        var worst = double.MaxValue;
        foreach (var color in new[] { lamp.Wax, lamp.WaxCool, lamp.Liquid, lamp.Background })
        {
            var under = Over(shade, opacity, Over(color, lava, lightPanel ? LightPanel : DarkPanel));
            var ink = lightPanel ? new Rgb(0x1A, 0x1A, 0x1A) : new Rgb(0xFF, 0xFF, 0xFF);
            worst = Math.Min(worst, Contrast(Over(ink, ArtistAlpha / 255.0, under), under));
        }
        return worst;
    }

    private static Rgb Over(Rgb top, double alpha, Rgb bottom)
    {
        byte Mix(byte t, byte b) => (byte)Math.Round(t * alpha + b * (1 - alpha));
        return new Rgb(Mix(top.R, bottom.R), Mix(top.G, bottom.G), Mix(top.B, bottom.B));
    }

    private static double Contrast(Rgb a, Rgb b)
    {
        var (x, y) = (Luminance(a), Luminance(b));
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static double Luminance(Rgb c)
    {
        static double Channel(byte v)
        {
            var x = v / 255.0;
            return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
