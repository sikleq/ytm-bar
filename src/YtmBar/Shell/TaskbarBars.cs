using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Полоски отдельным блоком на панели задач. Правый клик открывает меню настроек, левый сворачивает полоски
/// в маленькую кнопку с тающей пластинкой (и разворачивает обратно).
/// </summary>
public sealed class TaskbarBars : TaskbarChildWindow
{
    private const double BlockPaddingDip = 10;
    public const double CollapsedWidthDip = 32;
    private const double GlyphDip = 20;
    private const double RecordWidth = 70;
    private const double RecordHeight = 82;
    private const double PausedOpacity = 0.5;
    private static readonly Brush LabelBrush = Frozen(new LinearGradientBrush(Color.FromRgb(0x67, 0xE8, 0xF9), Color.FromRgb(0x08, 0x91, 0xB2), 45));
    private static readonly Brush PausedLabelBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x71, 0x71, 0x7A)));

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }
    // Та же тающая пластинка, что в иконке приложения (tools/gen_app_icon.py), в координатах 96×96.
    private const string MeltPath = "M16 42 A32 32 0 0 1 80 42 C80 52 78 56 76 58 C74 61 75 66 74 70 C73 75 68 75 68 70 " +
        "C68 66 67 63 64 63 C61 63 60 68 60 74 L60 86 L52 86 L52 70 C52 66 50 65 48 65 C45 65 44 68 43 72 " +
        "C42 76 36 76 36 71 C36 66 35 62 32 62 C29 62 28 66 27 68 C25 72 20 70 21 65 C22 60 16 52 16 42 Z";

    private readonly BarsVisualizer _visualizer = new() { Height = 22, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _block;
    private readonly Canvas _record;
    private readonly Ellipse _label;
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
        (_record, _label) = MeltingRecord();
        _pauseBadge = PauseBadge();
        _collapsedGlyph = new Viewbox
        {
            Width = GlyphDip,
            Height = GlyphDip,
            Child = new Canvas { Width = RecordWidth, Height = RecordHeight, Children = { _record, _pauseBadge } },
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

    public void ApplyLook(AppSettings settings, Color ink, Brush blockBackground, Brush hoverBackground)
    {
        _settings = settings;
        _ink = ink;
        // Почти прозрачный фон блока тоже ловит мышь: прозрачные пиксели прозрачного окна её пропускают.
        _blockBrush = blockBackground;
        _hoverBrush = hoverBackground;
        _collapsed = settings.BarsCollapsed;
        _block.Background = _block.IsMouseOver ? hoverBackground : blockBackground;
        _block.Padding = _collapsed ? new Thickness(0) : new Thickness(BlockPaddingDip, 0, BlockPaddingDip, 0);
        _block.Child = _collapsed ? _collapsedGlyph : _visualizer;
        _block.ToolTip = _collapsed ? "Развернуть полоски" : "Свернуть полоски";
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

    // На паузе пластинка тускнеет, ярлык серый, в углу жёлтый значок паузы — как значок в трее.
    private void UpdatePauseLook()
    {
        _record.Opacity = _playing ? 1 : PausedOpacity;
        _label.Fill = _playing ? LabelBrush : PausedLabelBrush;
        _pauseBadge.Visibility = _playing ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Значок свёрнутых полосок: чёрная тающая пластинка с розовой обводкой (видна и на тёмной панели)
    /// и голубым ярлыком, как в иконке приложения.
    /// </summary>
    private static (Canvas Record, Ellipse Label) MeltingRecord()
    {
        // Пластинка занимает x 16–80, y 10–86 из 96: холст обрезан по ней с полями под обводку.
        const double left = 13, top = 7;
        var vinyl = new LinearGradientBrush(Color.FromRgb(0x52, 0x52, 0x5B), Color.FromRgb(0x0A, 0x0A, 0x0A), 45);
        var record = new Path
        {
            Data = Geometry.Parse(MeltPath),
            Fill = vinyl,
            Stroke = new SolidColorBrush(Color.FromRgb(0xF4, 0x72, 0xB6)),
            StrokeThickness = 4,
            StrokeLineJoin = PenLineJoin.Round,
        };
        var label = new Ellipse { Width = 24, Height = 24, Fill = LabelBrush };
        var hole = new Ellipse { Width = 5, Height = 5, Fill = new SolidColorBrush(Color.FromRgb(0x08, 0x2F, 0x49)) };
        Canvas.SetLeft(record, -left);
        Canvas.SetTop(record, -top);
        Canvas.SetLeft(label, 36 - left);
        Canvas.SetTop(label, 30 - top);
        Canvas.SetLeft(hole, 45.5 - left);
        Canvas.SetTop(hole, 39.5 - top);
        return (new Canvas { Width = RecordWidth, Height = RecordHeight, Children = { record, label, hole } }, label);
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
        Canvas.SetLeft(badge, RecordWidth - 38);
        Canvas.SetTop(badge, RecordHeight - 38);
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
