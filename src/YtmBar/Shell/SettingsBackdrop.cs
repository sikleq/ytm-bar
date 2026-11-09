using System.Windows;
using System.Windows.Media;

namespace YtmBar.Shell;

/// <summary>
/// Фон вкладки настроек — ночное небо из иконки программы (просьба владельца 09.11.2026: ровный тёмный фон скучный):
/// фиолетовое свечение сверху слева, слабое розовое снизу справа и неподвижные звёзды. Рисуется один раз на размер окна,
/// без анимации: вкладка открыта подолгу, а движение фона отвлекало бы и тратило процессор. Звёзды заданы в долях окна
/// с постоянным зерном, поэтому при смене размера не прыгают.
/// </summary>
public sealed class SettingsBackdrop : FrameworkElement
{
    private const int StarCount = 170;
    private const int StarSeed = 20261109;
    private static readonly Brush Night = Frozen(new SolidColorBrush(Color.FromRgb(0x0D, 0x0D, 0x16)));
    private static readonly Brush VioletGlow = Glow(Color.FromRgb(0x63, 0x66, 0xF1), 0x40, new Point(0.12, -0.05), 0.75, 0.9);
    private static readonly Brush PinkGlow = Glow(Color.FromRgb(0xF4, 0x72, 0xB6), 0x1E, new Point(1.0, 1.05), 0.6, 0.7);
    private static readonly Brush IndigoMist = Glow(Color.FromRgb(0x3B, 0x2F, 0x8F), 0x22, new Point(0.6, 0.45), 0.7, 0.6);
    private static readonly (double X, double Y, double Size, byte Alpha)[] Stars = MakeStars();

    protected override void OnRender(DrawingContext dc)
    {
        var size = new Rect(RenderSize);
        if (size.IsEmpty || size.Width <= 0 || size.Height <= 0)
            return;
        dc.DrawRectangle(Night, null, size);
        dc.DrawRectangle(IndigoMist, null, size);
        dc.DrawRectangle(VioletGlow, null, size);
        dc.DrawRectangle(PinkGlow, null, size);
        foreach (var (x, y, radius, alpha) in Stars)
        {
            var center = new Point(x * size.Width, y * size.Height);
            // Крупные звёзды с мягким ореолом: без него они выглядели бы точками на экране, а не светом.
            if (radius > 1.3)
                dc.DrawEllipse(StarBrush((byte)(alpha / 5)), null, center, radius * 3.2, radius * 3.2);
            dc.DrawEllipse(StarBrush(alpha), null, center, radius, radius);
        }
    }

    private static (double, double, double, byte)[] MakeStars()
    {
        var random = new Random(StarSeed);
        var stars = new (double, double, double, byte)[StarCount];
        for (var i = 0; i < StarCount; i++)
        {
            // Мелких звёзд много, крупных мало: квадрат случайного числа сдвигает размеры к малым.
            var t = random.NextDouble();
            stars[i] = (random.NextDouble(), random.NextDouble(), 0.5 + t * t * 1.4, (byte)(0x28 + random.Next(0x90)));
        }
        return stars;
    }

    private static readonly Dictionary<byte, Brush> StarBrushes = [];

    private static Brush StarBrush(byte alpha)
    {
        if (!StarBrushes.TryGetValue(alpha, out var brush))
        {
            brush = Frozen(new SolidColorBrush(Color.FromArgb(alpha, 0xE8, 0xE6, 0xFF)));
            StarBrushes[alpha] = brush;
        }
        return brush;
    }

    private static Brush Glow(Color color, byte alpha, Point center, double radiusX, double radiusY) => Frozen(new RadialGradientBrush(
        [
            new GradientStop(Color.FromArgb(alpha, color.R, color.G, color.B), 0),
            new GradientStop(Color.FromArgb((byte)(alpha / 3), color.R, color.G, color.B), 0.55),
            new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1),
        ])
    {
        Center = center,
        GradientOrigin = center,
        RadiusX = radiusX,
        RadiusY = radiusY,
    });

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
