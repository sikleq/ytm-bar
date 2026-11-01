using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Кисти блоков панели задач по выбранной теме (<see cref="BlockTheme"/>). Настоящего размытия и преломления здесь нет:
/// окно встроено в панель и лежит поверх неё, размывать нечего. Стекло передают приёмы, которые работают без фона
/// (Apple Liquid Glass, WWDC 2025 и разборы эффекта): контур освещён по диагонали и узкие чёткие линии света у краёв.
/// Середина почти пустая, цвет обложки только у торцов: мягкая заливка всего блока, даже прозрачная, выглядела туманом
/// (владелец, 01.11.2026). Движется только цвет: двигающийся блик выглядел так, будто плавает сам блок.
/// Числа подобраны на глаз.
/// </summary>
public sealed record BlockLook(BlockTheme Theme, Brush Block, Brush BlockHover, Brush? Edge)
{
    private const byte HoverBoost = 0x12;
    private const byte GlassEdgeBoost = 0x06;
    private static readonly TimeSpan ColorDrift = TimeSpan.FromSeconds(13);
    // Цвет перетекает медленно: больше 15 кадров в секунду глаз не заметит, а окно на панели перерисовывается целиком.
    private const int DriftFramesPerSecond = 15;

    // Часы движения идут, только пока играет музыка, и общие для всех видов: иначе новый вид начинал бы с начала,
    // и цвет прыгал (01.11.2026: скачок раз в 15 с и на каждой паузе).
    private static readonly Stopwatch DriftClock = new();

    private IReadOnlyList<RadialGradientBrush> Moving { get; init; } = [];

    /// <summary>
    /// <paramref name="playing"/>: цвет перетекает, пока играет музыка; в паузе стоит и ничего не перерисовывает.
    /// Движение задаётся только здесь, до того как кисть попадёт в ресурсы окна: ресурсы замораживают кисть без анимации,
    /// и запустить её потом нельзя (01.11.2026 это падало при каждой смене обложки). Смена игры и паузы — новый вид.
    /// </summary>
    public static BlockLook Create(BlockTheme theme, IReadOnlyList<Rgb> coverColors, Color ink, bool playing)
    {
        var moving = playing && theme.Motion;
        if (moving)
            DriftClock.Start();
        else
            DriftClock.Stop();
        var blobs = theme.Glass ? ColorBlobs(theme, coverColors) : [];
        if (moving)
        {
            for (var i = 0; i < blobs.Count; i++)
            {
                var (from, to) = i == 0 ? (LeftBlob, RightBlob) : (RightBlob, LeftBlob);
                blobs[i].BeginAnimation(RadialGradientBrush.CenterProperty, Drift(from, to));
                blobs[i].BeginAnimation(RadialGradientBrush.GradientOriginProperty, Drift(from, to));
            }
        }
        return new BlockLook(
            theme,
            Fill(theme, coverColors, ink, boost: 0, blobs),
            Fill(theme, coverColors, ink, HoverBoost, blobs),
            theme.Edge ? EdgeBrush() : null) { Moving = blobs };
    }

    /// <summary>Остановить прежнее движение, когда вид сменился: иначе анимация шла бы впустую.</summary>
    public void StopMotion()
    {
        foreach (var blob in Moving.Where(b => !b.IsFrozen))
        {
            blob.BeginAnimation(RadialGradientBrush.CenterProperty, null);
            blob.BeginAnimation(RadialGradientBrush.GradientOriginProperty, null);
        }
    }

    private static readonly Point LeftBlob = new(0.02, 0.5);
    private static readonly Point RightBlob = new(0.98, 0.5);

    private static PointAnimation Drift(Point from, Point to)
    {
        var drift = new PointAnimation(from, to, ColorDrift)
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            // Отрицательное начало: анимация уже идёт столько, сколько идут часы.
            BeginTime = -TimeSpan.FromTicks(DriftClock.Elapsed.Ticks % (2 * ColorDrift.Ticks)),
        };
        Timeline.SetDesiredFrameRate(drift, DriftFramesPerSecond);
        return drift;
    }

    // Два пятна цветов обложки: ходят навстречу друг другу, поэтому цвет переливается, а блок стоит на месте.
    private static IReadOnlyList<RadialGradientBrush> ColorBlobs(BlockTheme theme, IReadOnlyList<Rgb> coverColors)
    {
        if (theme.TintAlpha is not { } alpha || CoverTint.Ends(coverColors) is not { } tint)
            return [];
        var at = CoverTint.DriftFraction(DriftClock.Elapsed, ColorDrift);
        return [Blob(tint.Left, alpha.Left, Between(LeftBlob, RightBlob, at)), Blob(tint.Right, alpha.Left, Between(RightBlob, LeftBlob, at))];
    }

    private static Point Between(Point from, Point to, double at) =>
        new(from.X + (to.X - from.X) * at, from.Y + (to.Y - from.Y) * at);

    private static RadialGradientBrush Blob(Rgb color, byte alpha, Point center) => new(
        [
            new GradientStop(Tinted(color, alpha), 0),
            new GradientStop(Tinted(color, 0), 1),
        ])
    {
        Center = center,
        GradientOrigin = center,
        RadiusX = 0.34,
        RadiusY = 1.2,
    };

    // Слои снизу вверх: цвет обложки, основа, блик и тёмная кромка.
    private static Brush Fill(BlockTheme theme, IReadOnlyList<Rgb> coverColors, Color ink, byte boost, IReadOnlyList<RadialGradientBrush> blobs)
    {
        var group = new DrawingGroup();
        foreach (var blob in blobs)
            group.Children.Add(Layer(blob));
        if (!theme.Glass && theme.TintAlpha is { } alpha && CoverTint.Ends(coverColors) is { } tint)
        {
            group.Children.Add(Layer(new LinearGradientBrush(
                Tinted(tint.Left, alpha.Left), Tinted(tint.Right, alpha.Right), new Point(0, 0.5), new Point(1, 0.5))));
        }
        group.Children.Add(Layer(Base(theme, ink, boost)));
        if (theme.Sheen)
        {
            group.Children.Add(Layer(new LinearGradientBrush(
                [
                    new GradientStop(White(0x40), 0),
                    new GradientStop(White(0x0C), 0.05),
                    new GradientStop(White(0x00), 0.14),
                    new GradientStop(White(0x00), 0.9),
                    new GradientStop(White(0x1C), 1),
                ],
                new Point(0, 0), new Point(0, 1))));
            group.Children.Add(Layer(GlintBrush()));
        }
        // Кисть с движущимся цветом нельзя заморозить; без него она замораживается, как обычно.
        var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
        return blobs.Count == 0 ? Frozen(brush) : brush;
    }

    // В стекле центр прозрачнее краёв: край сильнее преломляет свет, этим стекло и отличается от плоской заливки.
    private static Brush Base(BlockTheme theme, Color ink, byte boost)
    {
        var fill = (byte)(theme.FillAlpha + boost);
        if (!theme.Glass)
            return new SolidColorBrush(Color.FromArgb(fill, ink.R, ink.G, ink.B));
        return new RadialGradientBrush(
            [
                new GradientStop(White(fill), 0.35),
                new GradientStop(White((byte)(fill + GlassEdgeBoost)), 1),
            ])
        {
            Center = new Point(0.5, 0.5),
            GradientOrigin = new Point(0.5, 0.5),
            RadiusX = 0.75,
            RadiusY = 0.9,
        };
    }

    // Неподвижный блик у верхнего левого угла: свет падает оттуда же, откуда ярче всего контур.
    private static RadialGradientBrush GlintBrush() => new(
        [
            new GradientStop(White(0x2C), 0),
            new GradientStop(White(0x00), 1),
        ])
    {
        Center = new Point(0.05, 0),
        GradientOrigin = new Point(0.05, 0),
        RadiusX = 0.12,
        RadiusY = 0.45,
    };

    // Свет падает сверху слева: там контур ярче всего, снизу справа отражённый свет слабее, посередине почти нет.
    private static Brush EdgeBrush() => Frozen(new LinearGradientBrush(
        [
            new GradientStop(White(0xD0), 0),
            new GradientStop(White(0x18), 0.45),
            new GradientStop(White(0x18), 0.6),
            new GradientStop(White(0x80), 1),
        ],
        new Point(0, 0), new Point(1, 1)));

    private static GeometryDrawing Layer(Brush brush) => new(brush, null, new RectangleGeometry(new Rect(0, 0, 1, 1)));

    private static Color White(byte alpha) => Color.FromArgb(alpha, 0xFF, 0xFF, 0xFF);

    private static Color Tinted(Rgb color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
