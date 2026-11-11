using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Кисти блоков панели задач по выбранной теме (<see cref="BlockTheme"/>). Настоящего размытия и преломления здесь нет:
/// окно встроено в панель и лежит поверх неё, размывать нечего. Стекло передают приёмы, которые работают без фона
/// (Apple Liquid Glass, WWDC 2025 и разборы эффекта): контур освещён по диагонали и узкие чёткие линии света у краёв.
/// Основа почти пустая: мягкая заливка всего блока, даже прозрачная, выглядела туманом (владелец, 01.11.2026). Под стеклом —
/// лавовая лампа (<see cref="LavaSim"/>). Движется только лава: двигающийся блик выглядел так, будто плавает сам блок.
/// Числа подобраны на глаз.
/// </summary>
public sealed record BlockLook(BlockTheme Theme, Brush Block, Brush BlockHover, Brush? Edge)
{
    private const byte HoverBoost = 0x12;
    private const byte GlassEdgeBoost = 0x06;

    /// <summary>
    /// Вид блоков. Под стеклом — лавовая лампа (<see cref="LavaSurface.Widget"/>): одна на все блоки, поэтому вид, созданный заново
    /// на новой песне или паузе, продолжает её с того же места. Цвета и движение лампы задаёт панель, а не вид.
    /// </summary>
    public static BlockLook Create(BlockTheme theme, IReadOnlyList<Rgb> coverColors, Color ink)
    {
        var opacity = theme.Glass ? LavaOpacity(theme.Tint) : null;
        var lava = opacity is { } o ? LavaSurface.Widget.CreateBrush(o, LavaSurface.WidgetAspect) : null;
        return new BlockLook(
            theme,
            Fill(theme, coverColors, ink, boost: 0, lava),
            Fill(theme, coverColors, ink, HoverBoost, lava),
            theme.Edge ? EdgeBrush(theme.Glass ? theme.GlassBody.Light : 1) : null)
        { CoverColors = coverColors, Ink = ink, Lava = opacity };
    }

    /// <summary>Цвета обложки, из которых собран вид (образец лампы «Из обложки» в настройках).</summary>
    public IReadOnlyList<Rgb> CoverColors { get; private init; } = [];
    private Color Ink { get; init; }

    /// <summary>Насколько видна лава под стеклом; null — лавы нет.</summary>
    public double? Lava { get; private init; }
    private readonly Dictionary<int, (Brush Block, Brush Hover)> _fitted = [];
    private static readonly ConditionalWeakTable<FrameworkElement, StrongBox<(BlockLook Look, Action<Brush, Brush> Apply)>> Targets = new();

    /// <summary>
    /// Кисти под пропорции блока. Слои кисти рисуются в квадрате 1×1 и растягиваются на блок: лава общего вида рассчитана
    /// на блок 5:1, а в узком блоке её шары растягивались вширь (жалоба владельца 11.11.2026). Без лавы — общие кисти.
    /// </summary>
    public (Brush Block, Brush Hover) ForAspect(double aspect)
    {
        if (Lava is not { } opacity || !double.IsFinite(aspect) || aspect <= 0)
            return (Block, BlockHover);
        var key = (int)Math.Round(Math.Clamp(aspect, 0.2, 20) * 10);
        if (!_fitted.TryGetValue(key, out var brushes))
        {
            var lava = LavaSurface.Widget.CreateBrush(opacity, key / 10.0);
            brushes = (Fill(Theme, CoverColors, Ink, 0, lava), Fill(Theme, CoverColors, Ink, HoverBoost, lava));
            _fitted[key] = brushes;
        }
        return brushes;
    }

    private (Brush Block, Brush Hover)? _plain;

    /// <summary>То же стекло без лавы: у визуализатора своя картинка, лава под ним мешала (просьба владельца 11.11.2026).</summary>
    public (Brush Block, Brush Hover) Plain => Lava is null
        ? (Block, BlockHover)
        : _plain ??= (Fill(Theme, CoverColors, Ink, 0, null), Fill(Theme, CoverColors, Ink, HoverBoost, null));

    /// <summary>Давать блоку кисти под его размер сейчас и после каждого изменения размера; новый вид сменяет прежний.</summary>
    public void Fit(FrameworkElement block, Action<Brush, Brush> apply)
    {
        if (Targets.TryGetValue(block, out var target))
        {
            target.Value = (this, apply);
        }
        else
        {
            target = new StrongBox<(BlockLook, Action<Brush, Brush>)>((this, apply));
            Targets.Add(block, target);
            block.SizeChanged += (_, _) => target.Value.Look.ApplyFit(block, target.Value.Apply);
        }
        ApplyFit(block, apply);
    }

    /// <summary>
    /// Рисунок в настройках: каждому блоку с кистью «Block» — лава под его форму. Блоки находятся, когда рисунок построен:
    /// кисть у них из ресурсов, и узнать блок можно только по ней.
    /// </summary>
    public void FitAll(FrameworkElement root)
    {
        if (Lava is null)
            return;
        root.Loaded += (_, _) =>
        {
            foreach (var border in Descendants(root).OfType<System.Windows.Controls.Border>()
                .Where(b => ReferenceEquals(b.Background, Block) || ReferenceEquals(b.Background, BlockHover)).ToList())
            {
                Fit(border, (fill, hover) =>
                {
                    border.Resources["Block"] = fill;
                    border.Resources["BlockHover"] = hover;
                });
            }
        };
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var grandchild in Descendants(child))
                yield return grandchild;
        }
    }

    private void ApplyFit(FrameworkElement block, Action<Brush, Brush> apply)
    {
        var (fill, hover) = block.ActualHeight >= 1 ? ForAspect(block.ActualWidth / block.ActualHeight) : (Block, BlockHover);
        apply(fill, hover);
    }

    /// <summary>Насколько видна лава под стеклом; «Оттенок обложки» выключен — лавы нет.</summary>
    public static double? LavaOpacity(TintLevel tint) => tint switch
    {
        TintLevel.Weak => 0.45,
        TintLevel.Medium => 0.7,
        TintLevel.Strong => 0.92,
        _ => null,
    };

    // Слои снизу вверх: цвет обложки, основа, блик и тёмная кромка.
    private static Brush Fill(BlockTheme theme, IReadOnlyList<Rgb> coverColors, Color ink, byte boost, ImageBrush? lava)
    {
        var group = new DrawingGroup();
        if (lava is not null)
            group.Children.Add(Layer(lava));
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
        // Кисть с живой лавой нельзя заморозить: картинка в ней меняется. Без лавы она замораживается, как обычно.
        var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
        // Кисть-рисунок WPF по умолчанию перерисовывает в новую текстуру на каждом кадре окна, хотя слои стекла не меняются:
        // с запоминанием окна на панели тратят на ~9% меньше (замер 11.11.2026). Кисть с живой лавой меняется каждый кадр,
        // ей запоминание ничего не даёт.
        if (lava is null)
            RenderOptions.SetCachingHint(brush, CachingHint.Cache);
        return lava is null ? Frozen(brush) : brush;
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
