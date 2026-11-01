using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Полоски отдельным блоком на панели задач. Правый клик открывает меню настроек, левый сворачивает полоски
/// в маленькую кнопку с тремя «тающими» столбиками (и разворачивает обратно).
/// </summary>
public sealed class TaskbarBars : TaskbarChildWindow
{
    private const double BlockPaddingDip = 10;
    public const double CollapsedWidthDip = 32;
    private const double GlyphDip = 20;
    private const double GlyphWidth = 64;
    private const double GlyphHeight = 80;
    private const double PausedOpacity = 0.55;
    // Столбики в цветах неба иконки приложения (розовый → индиго); на паузе — серые.
    private static readonly Brush BarsGlyphBrush = Frozen(new LinearGradientBrush(
        Color.FromRgb(0xF4, 0x72, 0xB6), Color.FromRgb(0x63, 0x66, 0xF1), 90));
    private static readonly Brush PausedGlyphBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x8A, 0x8A, 0x93)));

    // Три столбика эквалайзера, стекающие каплями, как пластинка в иконке приложения: x, верх, длина капли.
    private static readonly (double X, double Top, double Drip)[] GlyphBars = [(4, 30, 8), (25, 8, 14), (46, 40, 10)];
    private const double GlyphBarWidth = 14;
    private const double GlyphBarBottom = 62;
    // Пока музыка играет, столбики свёрнутой кнопки «дышат»: каждый сжимается к низу в своём ритме.
    private static readonly (double Low, double Seconds)[] GlyphBeat = [(0.55, 0.47), (0.7, 0.62), (0.5, 0.53)];

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    private readonly BarsVisualizer _visualizer = new() { Height = 22, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _block;
    private readonly Canvas _glyph;
    private readonly List<Path> _glyphBars;
    private readonly Canvas _pauseBadge;
    private readonly Viewbox _collapsedGlyph;
    private bool _collapsed;
    private bool _playing;
    private AppSettings _settings = new();
    private Color _ink = Colors.White;
    private IReadOnlyList<Rgb> _coverColors = [];
    private Brush _blockBrush = Brushes.Transparent;
    private Brush _hoverBrush = Brushes.Transparent;

    public TaskbarBars(Action showMenu, Action toggleCollapsed)
    {
        Title = "YTM Bar Bars";
        Width = WidthDip(BarsWidth.Narrow, collapsed: false);
        Height = 48;
        (_glyph, _glyphBars) = DrippingBars();
        _pauseBadge = PauseBadge();
        _collapsedGlyph = new Viewbox
        {
            Width = GlyphDip,
            Height = GlyphDip,
            Child = new Canvas { Width = GlyphWidth, Height = GlyphHeight, Children = { _glyph, _pauseBadge } },
        };
        _block = new Border
        {
            Margin = new Thickness(0, 4, 0, 4),
            Padding = new Thickness(BlockPaddingDip, 0, BlockPaddingDip, 0),
            CornerRadius = new CornerRadius(6),
            Child = _visualizer,
        };
        Content = _block;
        MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            showMenu();
        };
        _block.MouseLeftButtonUp += (_, _) => toggleCollapsed();
        _block.MouseEnter += (_, _) => _block.Background = _hoverBrush;
        _block.MouseLeave += (_, _) => _block.Background = _blockBrush;
        UpdatePauseLook();
    }

    /// <summary>Ширина блока вместе с отступами.</summary>
    public static double WidthDip(BarsWidth width, bool collapsed) => collapsed ? CollapsedWidthDip : width switch
    {
        BarsWidth.Medium => 104,
        BarsWidth.Wide => 164,
        _ => 64,
    };

    public bool Playing
    {
        set
        {
            _visualizer.Playing = value;
            _playing = value;
            UpdatePauseLook();
        }
    }

    public AudioSpectrum? Audio
    {
        set => _visualizer.Audio = value;
    }

    // Иначе таймер кадров погибшего окна крутился бы вечно и вместе с новым читал общий звук (аудит 31.10.2026).
    protected override void Release() => _visualizer.Stop();

    public void ApplyLook(AppSettings settings, Color ink, BlockLook look)
    {
        _settings = settings;
        _block.CornerRadius = new CornerRadius(look.Theme.Radius);
        _block.BorderThickness = new Thickness(look.Edge is null ? 0 : 1);
        _block.BorderBrush = look.Edge;
        _ink = ink;
        // Почти прозрачный фон блока тоже ловит мышь: прозрачные пиксели прозрачного окна её пропускают.
        _blockBrush = look.Block;
        _hoverBrush = look.BlockHover;
        _collapsed = settings.BarsCollapsed;
        _block.Background = _block.IsMouseOver ? look.BlockHover : look.Block;
        _block.Padding = _collapsed ? new Thickness(0) : new Thickness(BlockPaddingDip, 0, BlockPaddingDip, 0);
        _block.Child = _collapsed ? _collapsedGlyph : _visualizer;
        _block.ToolTip = _collapsed ? "Развернуть полоски" : "Свернуть полоски";
        UpdatePauseLook();
        ApplyColors();
    }

    /// <summary>Яркие цвета обложки новой песни (для палитры «Из обложки»).</summary>
    public void SetCoverColors(IReadOnlyList<Rgb> colors)
    {
        _coverColors = colors;
        if (_settings.BarsPalette == BarsPalette.Cover)
            ApplyColors();
    }

    private void ApplyColors()
    {
        // Обложка серая или ещё не загрузилась — обычный «закат».
        var colors = _settings.BarsPalette switch
        {
            BarsPalette.Cover => _coverColors,
            BarsPalette.Custom => CoverColors.Parse(_settings.BarsCustomColors),
            _ => [],
        };
        if (colors.Count == 0)
        {
            var palette = _settings.BarsPalette is BarsPalette.Cover or BarsPalette.Custom ? BarsPalette.Sunset : _settings.BarsPalette;
            _visualizer.SetLook(CreateBrush(palette, _ink), _settings.BarsMode);
            return;
        }
        var wpf = colors.Select(c => Color.FromRgb(c.R, c.G, c.B)).ToList();
        var solid = new SolidColorBrush(wpf[0]);
        solid.Freeze();
        _visualizer.SetLook(solid, _settings.BarsMode, wpf);
    }

    // На паузе столбики серые и тусклее, в углу жёлтый значок паузы — как значок в трее; пока играет — «дышат».
    private void UpdatePauseLook()
    {
        _glyph.Opacity = _playing ? 1 : PausedOpacity;
        _pauseBadge.Visibility = _playing ? Visibility.Collapsed : Visibility.Visible;
        var animate = _playing && _collapsed;
        for (var i = 0; i < _glyphBars.Count; i++)
        {
            var bar = _glyphBars[i];
            bar.Fill = _playing ? BarsGlyphBrush : PausedGlyphBrush;
            var scale = (ScaleTransform)bar.RenderTransform;
            if (!animate)
            {
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                continue;
            }
            if (scale.HasAnimatedProperties)
                continue;
            var (low, seconds) = GlyphBeat[i % GlyphBeat.Length];
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, low, TimeSpan.FromSeconds(seconds))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
            });
        }
    }

    /// <summary>
    /// Значок свёрнутых полосок: три столбика эквалайзера разной высоты, низ каждого стекает каплей. Свой значок,
    /// а не пластинка: пластинка — значок приложения в трее.
    /// </summary>
    private static (Canvas Glyph, List<Path> Bars) DrippingBars()
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        var bars = new List<Path>();
        foreach (var (x, top, drip) in GlyphBars)
        {
            const double w = GlyphBarWidth, r = GlyphBarWidth / 2, bottom = GlyphBarBottom;
            // Скруглённый верх, справа капля вниз на drip, слева низ тоже чуть оплывает.
            var data = string.Format(culture,
                "M{0},{1} A{2},{2} 0 0 1 {3},{1} L{3},{4} C{3},{5} {6},{7} {8},{7} C{9},{7} {10},{5} {10},{4} " +
                "C{10},{11} {12},{11} {13},{4} L{0},{4} Z",
                x, top + r, r, x + w, bottom, bottom + drip * 0.6, x + w - 1.5, bottom + drip, x + w * 0.62,
                x + w * 0.38, x + w * 0.38, bottom + 3, x + w * 0.2, x);
            bars.Add(new Path
            {
                Data = Geometry.Parse(data),
                Fill = BarsGlyphBrush,
                RenderTransform = new ScaleTransform(1, 1, x + w / 2, bottom),
            });
        }
        var glyph = new Canvas { Width = GlyphWidth, Height = GlyphHeight };
        foreach (var bar in bars)
            glyph.Children.Add(bar);
        return (glyph, bars);
    }

    private static Canvas PauseBadge()
    {
        var amber = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
        var dark = new SolidColorBrush(Color.FromRgb(0x1C, 0x19, 0x17));
        var badge = new Canvas
        {
            Width = 40,
            Height = 40,
            Children =
            {
                new Ellipse { Width = 40, Height = 40, Fill = amber },
                Bar(12.5), Bar(22.5),
            },
        };
        Canvas.SetLeft(badge, GlyphWidth - 34);
        Canvas.SetTop(badge, GlyphHeight - 38);
        return badge;

        Rectangle Bar(double x)
        {
            var bar = new Rectangle { Width = 5, Height = 18, RadiusX = 1.5, RadiusY = 1.5, Fill = dark };
            Canvas.SetLeft(bar, x);
            Canvas.SetTop(bar, 11);
            return bar;
        }
    }

    private static Brush CreateBrush(BarsPalette palette, Color ink)
    {
        Brush brush = palette switch
        {
            BarsPalette.Sunset => new LinearGradientBrush(Color.FromRgb(0xFF, 0x5C, 0x93), Color.FromRgb(0xFF, 0xB3, 0x5C), 90),
            BarsPalette.YouTubeRed => new LinearGradientBrush(Color.FromRgb(0xFF, 0x00, 0x33), Color.FromRgb(0xFF, 0x6B, 0x6B), 90),
            BarsPalette.Accent => Accent(),
            _ => new SolidColorBrush(ink),
        };
        brush.Freeze();
        return brush;
    }

    private static Brush Accent()
    {
        var accent = SystemTheme.AccentColor();
        var light = Color.FromRgb(
            (byte)(accent.R + (255 - accent.R) / 2),
            (byte)(accent.G + (255 - accent.G) / 2),
            (byte)(accent.B + (255 - accent.B) / 2));
        return new LinearGradientBrush(light, accent, 90);
    }
}
