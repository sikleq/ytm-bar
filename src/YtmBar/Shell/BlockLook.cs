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
/// Основа почти пустая: мягкая заливка всего блока, даже прозрачная, выглядела туманом (владелец, 01.11.2026). Цвет обложки —
/// отдельные пятна, которые плавают как в лавовой лампе (<see cref="LavaLamp"/>). Движется только цвет: двигающийся блик
/// выглядел так, будто плавает сам блок. Числа подобраны на глаз.
/// </summary>
public sealed record BlockLook(BlockTheme Theme, Brush Block, Brush BlockHover, Brush? Edge)
{
    private const byte HoverBoost = 0x12;
    private const byte GlassEdgeBoost = 0x06;
    // Пятна плывут медленно: больше 15 кадров в секунду глаз не заметит, а окно на панели перерисовывается целиком.
    private const int LavaFramesPerSecond = 15;
    // Цвет новой песни перетекает из прежнего: смена одним кадром на всех блоках выглядела морганием (01.11.2026).
    private static readonly TimeSpan TintFade = TimeSpan.FromMilliseconds(450);

    // Часы движения идут, только пока играет музыка, и общие для всех видов: иначе новый вид начинал бы с начала,
    // и цвет прыгал (01.11.2026: скачок раз в 15 с и на каждой паузе).
    private static readonly Stopwatch LavaClock = new();

    private IReadOnlyList<RadialGradientBrush> Moving { get; init; } = [];
    private IReadOnlyList<Rgb> CoverColors { get; init; } = [];

    /// <summary>
    /// <paramref name="playing"/>: пятна плывут, пока играет музыка; в паузе стоят и ничего не перерисовывают.
    /// Движение задаётся только здесь, до того как кисть попадёт в ресурсы окна: ресурсы замораживают кисть без анимации,
    /// и запустить её потом нельзя (01.11.2026 это падало при каждой смене обложки). Смена игры и паузы — новый вид.
    /// </summary>
    public static BlockLook Create(BlockTheme theme, IReadOnlyList<Rgb> coverColors, Color ink, bool playing, BlockLook? previous = null)
    {
        var moving = playing && theme.Motion;
        if (moving)
            LavaClock.Start();
        else
            LavaClock.Stop();
        var blobs = theme.Glass ? ColorBlobs(theme, coverColors, previous?.CoverColors ?? []) : [];
        if (moving)
        {
            for (var i = 0; i < blobs.Count; i++)
            {
                blobs[i].BeginAnimation(RadialGradientBrush.CenterProperty, Float(LavaLamp.Paths[i]));
                blobs[i].BeginAnimation(RadialGradientBrush.GradientOriginProperty, Float(LavaLamp.Paths[i]));
                blobs[i].BeginAnimation(RadialGradientBrush.RadiusXProperty, Swing(LavaLamp.Widths[i]));
                ((RotateTransform)blobs[i].RelativeTransform).BeginAnimation(RotateTransform.AngleProperty, Swing(LavaLamp.Tilts[i]));
            }
        }
        return new BlockLook(
            theme,
            Fill(theme, coverColors, ink, boost: 0, blobs),
            Fill(theme, coverColors, ink, HoverBoost, blobs),
            theme.Edge ? EdgeBrush(theme.Glass ? theme.GlassBody.Light : 1) : null) { Moving = blobs, CoverColors = coverColors };
    }

    /// <summary>Остановить прежнее движение, когда вид сменился: иначе анимация шла бы впустую.</summary>
    public void StopMotion()
    {
        foreach (var blob in Moving.Where(b => !b.IsFrozen))
        {
            blob.BeginAnimation(RadialGradientBrush.CenterProperty, null);
            blob.BeginAnimation(RadialGradientBrush.GradientOriginProperty, null);
            blob.BeginAnimation(RadialGradientBrush.RadiusXProperty, null);
            blob.RelativeTransform.BeginAnimation(RotateTransform.AngleProperty, null);
        }
    }

    private static DoubleAnimation Swing(LavaSwing swing)
    {
        var animation = new DoubleAnimation(swing.Low, swing.High, swing.Period / 2)
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            BeginTime = -TimeSpan.FromTicks(LavaClock.Elapsed.Ticks % swing.Period.Ticks),
        };
        Timeline.SetDesiredFrameRate(animation, LavaFramesPerSecond);
        return animation;
    }

    private static PointAnimationUsingKeyFrames Float(LavaPath path)
    {
        var animation = new PointAnimationUsingKeyFrames
        {
            Duration = path.Period,
            RepeatBehavior = RepeatBehavior.Forever,
            // Отрицательное начало: анимация уже идёт столько, сколько идут часы.
            BeginTime = -TimeSpan.FromTicks(LavaClock.Elapsed.Ticks % path.Period.Ticks),
        };
        var easing = new SineEase { EasingMode = EasingMode.EaseInOut };
        animation.KeyFrames.Add(new LinearPointKeyFrame(ToPoint(path.Points[0]), KeyTime.FromTimeSpan(TimeSpan.Zero)));
        for (var i = 1; i <= path.Points.Count; i++)
        {
            animation.KeyFrames.Add(new EasingPointKeyFrame(
                ToPoint(path.Points[i % path.Points.Count]),
                KeyTime.FromTimeSpan(path.Period * i / path.Points.Count),
                easing));
        }
        Timeline.SetDesiredFrameRate(animation, LavaFramesPerSecond);
        return animation;
    }

    // По пятну на цвет: каждое плывёт своим путём, а блок стоит на месте.
    private static IReadOnlyList<RadialGradientBrush> ColorBlobs(BlockTheme theme, IReadOnlyList<Rgb> coverColors, IReadOnlyList<Rgb> previous)
    {
        if (theme.TintAlpha is not { } alpha)
            return [];
        var was = LavaLamp.Colors(previous);
        return LavaLamp.Colors(coverColors)
            .Select((color, i) => Blob(color, i < was.Count ? was[i] : null, alpha.Left, ToPoint(LavaLamp.Paths[i].At(LavaClock.Elapsed)),
                LavaLamp.Widths[i].At(LavaClock.Elapsed), LavaLamp.Tilts[i].At(LavaClock.Elapsed)))
            .ToList();
    }

    private static Point ToPoint((double X, double Y) point) => new(point.X, point.Y);

    // Плотная середина и край, сходящий на нет плавно: без ступеньки посередине полоса выглядит светом, а не столбом.
    private static RadialGradientBrush Blob(Rgb color, Rgb? was, byte alpha, Point center, double width, double tilt) => new(
        [
            Stop(color, was, alpha, 0),
            Stop(color, was, (byte)(alpha * 0.85), 0.25),
            Stop(color, was, (byte)(alpha * 0.45), 0.55),
            Stop(color, was, (byte)(alpha * 0.12), 0.8),
            new GradientStop(Tinted(color, 0), 1),
        ])
    {
        Center = center,
        GradientOrigin = center,
        RadiusX = width,
        RadiusY = 1.0,
        RelativeTransform = new RotateTransform(tilt, 0.5, 0.5),
    };

    private static GradientStop Stop(Rgb color, Rgb? was, byte alpha, double offset)
    {
        var stop = new GradientStop(Tinted(color, alpha), offset);
        if (was is { } from && from != color)
            stop.BeginAnimation(GradientStop.ColorProperty, new ColorAnimation(Tinted(from, alpha), Tinted(color, alpha), TintFade));
        return stop;
    }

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
        if (theme.Glass)
            group.Children.Add(Layer(RimBrush(theme.GlassBody.Rim, theme.GlassBody.Band)));
        if (theme.Sheen)
        {
            var light = theme.Glass ? theme.GlassBody.Light : 1;
            group.Children.Add(Layer(new LinearGradientBrush(
                [
                    new GradientStop(White(Scaled(0x40, light)), 0),
                    new GradientStop(White(Scaled(0x0C, light)), 0.05),
                    new GradientStop(White(0x00), 0.14),
                    new GradientStop(White(0x00), 0.9),
                    new GradientStop(White(Scaled(0x1C, light)), 1),
                ],
                new Point(0, 0), new Point(0, 1))));
            group.Children.Add(Layer(GlintBrush(light)));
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
    private static RadialGradientBrush GlintBrush(double light) => new(
        [
            new GradientStop(White(Scaled(0x2C, light)), 0),
            new GradientStop(White(0x00), 1),
        ])
    {
        Center = new Point(0.05, 0),
        GradientOrigin = new Point(0.05, 0),
        RadiusX = 0.12,
        RadiusY = 0.45,
    };

    // Свет падает сверху слева: там контур ярче всего, снизу справа слабее. Посередине контур не гаснет: цвет под стеклом был бы
    // ярче него, глаз шёл бы по соседней строке пикселей, и прямой край казался изогнутым (жалоба владельца 01.11.2026).
    private static Brush EdgeBrush(double light) => Frozen(new LinearGradientBrush(
        [
            new GradientStop(White(Scaled(0xC0, light)), 0),
            new GradientStop(White(Scaled(0x70, light)), 0.45),
            new GradientStop(White(Scaled(0x70, light)), 0.6),
            new GradientStop(White(Scaled(0x98, light)), 1),
        ],
        new Point(0, 0), new Point(1, 1)));

    // Толщина стекла: свет собирается у верхнего и нижнего края, середина остаётся прозрачной. Снизу полоса слабее: свет сверху.
    internal static LinearGradientBrush RimBrush(byte rim, double band) => new(
        [
            new GradientStop(White(rim), 0),
            new GradientStop(White(0x00), band),
            new GradientStop(White(0x00), 1 - band * 0.8),
            new GradientStop(White((byte)(rim * 0.7)), 1),
        ],
        new Point(0, 0), new Point(0, 1));

    private static byte Scaled(byte alpha, double light) => (byte)Math.Clamp(Math.Round(alpha * light), 0, 255);

    private static GeometryDrawing Layer(Brush brush) => new(brush, null, new RectangleGeometry(new Rect(0, 0, 1, 1)));

    private static Color White(byte alpha) => Color.FromArgb(alpha, 0xFF, 0xFF, 0xFF);

    private static Color Tinted(Rgb color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
}
