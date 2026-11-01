namespace YtmBar.Core;

/// <summary>Путь одного пятна по блоку: три точки по кругу, координаты в долях блока, движение с плавным замедлением у каждой точки.</summary>
public sealed record LavaPath(TimeSpan Period, IReadOnlyList<(double X, double Y)> Points)
{
    /// <summary>
    /// Где пятно через <paramref name="elapsed"/> от начала. Та же кривая, что у анимации (SineEase, EaseInOut на каждом отрезке),
    /// поэтому вид, созданный заново на паузе или на новой песне, продолжает с той же точки.
    /// </summary>
    public (double X, double Y) At(TimeSpan elapsed)
    {
        var part = (elapsed.TotalSeconds % Period.TotalSeconds) / Period.TotalSeconds * Points.Count;
        var index = Math.Min((int)part, Points.Count - 1);
        var eased = (1 - Math.Cos(Math.PI * (part - index))) / 2;
        var (from, to) = (Points[index], Points[(index + 1) % Points.Count]);
        return (from.X + (to.X - from.X) * eased, from.Y + (to.Y - from.Y) * eased);
    }
}

/// <summary>Величина, которая плавно ходит между двумя значениями: синус с периодом <paramref name="Period"/>, та же кривая, что у анимации.</summary>
public sealed record LavaSwing(TimeSpan Period, double Low, double High)
{
    public double At(TimeSpan elapsed) =>
        Low + (High - Low) * (1 - Math.Cos(2 * Math.PI * (elapsed.TotalSeconds % Period.TotalSeconds) / Period.TotalSeconds)) / 2;
}

/// <summary>
/// Лавовая лампа за стеклом: цвета обложки медленно плавают по блоку разными путями, расходятся и сливаются. Периоды взаимно простые,
/// поэтому узор долго не повторяется и не выглядит кругом (вариант, выбранный владельцем 01.11.2026).
/// </summary>
public static class LavaLamp
{
    public static readonly IReadOnlyList<LavaPath> Paths =
    [
        new(TimeSpan.FromSeconds(19), [(0.09, 0.10), (0.65, 0.60), (0.89, 0.00)]),
        new(TimeSpan.FromSeconds(23), [(0.83, 0.65), (0.35, 0.05), (0.51, 0.75)]),
        new(TimeSpan.FromSeconds(29), [(0.53, -0.05), (0.93, 0.70), (0.21, 0.50)]),
    ];

    /// <summary>
    /// Ширина пятна в долях блока: полоса то сжимается, то расплывается. Наклон в градусах: она не стоит столбом, а качается
    /// (просьба владельца 01.11.2026: сейчас будто ровная толстая полоса ходит влево-вправо). Блок вытянут, поэтому 4° заметно косят.
    /// </summary>
    public static readonly IReadOnlyList<LavaSwing> Widths =
    [
        new(TimeSpan.FromSeconds(13), 0.2, 0.36),
        new(TimeSpan.FromSeconds(17), 0.24, 0.4),
        new(TimeSpan.FromSeconds(11), 0.18, 0.32),
    ];

    public static readonly IReadOnlyList<LavaSwing> Tilts =
    [
        new(TimeSpan.FromSeconds(15), -4, 4),
        new(TimeSpan.FromSeconds(19), 3, -4),
        new(TimeSpan.FromSeconds(23), -3, 5),
    ];

    /// <summary>Цвет каждого пятна: самые заметные цвета обложки; если их меньше, чем пятен, они повторяются.</summary>
    public static IReadOnlyList<Rgb> Colors(IReadOnlyList<Rgb> palette) =>
        palette.Count == 0 ? [] : Paths.Select((_, i) => palette[i % palette.Count]).ToList();
}
