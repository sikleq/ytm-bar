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
    private const double GlyphPlatePaddingDip = 3;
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

    private static readonly Brush PreviewBackdrop = Frozen(new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1C)));
    private const double ReactionDip = 30;
    private const double ReactionRingDip = 24;
    private static readonly Brush HeartBrush = Frozen(new SolidColorBrush(Color.FromRgb(0xFF, 0x4E, 0x8C)));
    private static readonly Brush SadBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x9D, 0xB4, 0xD0)));

    private readonly Path _reactionIcon = new() { Width = 960, Height = 960 };
    private readonly Viewbox _reaction = new() { Width = ReactionDip, Height = ReactionDip, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly ScaleTransform _reactionScale = new();
    private readonly TranslateTransform _reactionMove = new();
    private readonly System.Windows.Shapes.Ellipse _reactionRing = new()
    {
        Width = ReactionRingDip,
        Height = ReactionRingDip,
        StrokeThickness = 1.5,
        Stroke = HeartBrush,
        Opacity = 0,
        RenderTransformOrigin = new Point(0.5, 0.5),
    };
    private readonly ScaleTransform _reactionRingScale = new();
    private ReactionFlightWindow? _flight;
    private readonly Border _reactionFlash = new() { Margin = new Thickness(0, 4, 0, 4), Opacity = 0, IsHitTestVisible = false };
    private readonly BarsVisualizer _visualizer = new() { Height = 22, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _block;
    // Под полосками своя лава: картинка ровно в пиксели блока, без растяжения (растянутая картинка в кисти блока стоила треть ядра:
    // окно полосок перерисовывается 60 раз в секунду). Шарики подпрыгивают под бас (просьба владельца 11.11.2026).
    private readonly Image _lavaLayer = new() { IsHitTestVisible = false, Stretch = Stretch.Fill };
    private readonly Border _lavaClip = new() { IsHitTestVisible = false };
    private readonly Grid _blockBody = new();
    private UIElement? _content;
    private double? _lavaOpacity;
    private LavaSurface? _lava;
    private readonly Canvas _glyph;
    private readonly List<Path> _glyphBars;
    private readonly Canvas _pauseBadge;
    private readonly Border _collapsedGlyph;
    private bool _collapsed;
    private bool _playing;
    private AppSettings _settings = new();
    private AudioSpectrum? _audio;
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
        // На мягком круглом пятне без края: за блоком плавают цвета обложки, и цветной значок на них почти терялся, а плашка
        // с краем бросалась в глаза (просьбы владельца 01.11.2026).
        _collapsedGlyph = new Border
        {
            Padding = new Thickness(GlyphPlatePaddingDip),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Viewbox
            {
                Width = GlyphDip,
                Height = GlyphDip,
                Child = new Canvas { Width = GlyphWidth, Height = GlyphHeight, Children = { _glyph, _pauseBadge } },
            },
        };
        _block = new Border
        {
            Margin = new Thickness(0, 4, 0, 4),
            CornerRadius = new CornerRadius(6),
            Child = _blockBody,
        };
        _visualizer.Margin = new Thickness(BlockPaddingDip, 0, BlockPaddingDip, 0);
        _lavaClip.Child = _lavaLayer;
        RenderOptions.SetBitmapScalingMode(_lavaLayer, BitmapScalingMode.NearestNeighbor);
        _blockBody.Children.Add(_lavaClip);
        _blockBody.Children.Add(_visualizer);
        _content = _visualizer;
        _lavaClip.SizeChanged += (_, _) => FitLavaLayer();
        _visualizer.Stepped += () => _lava?.Advance();
        IsVisibleChanged += (_, _) => FitLavaLayer();
        _reaction.Child = new Canvas { Width = 960, Height = 960, Children = { _reactionIcon } };
        _reaction.RenderTransform = new TransformGroup { Children = { _reactionScale, _reactionMove } };
        _reactionRing.RenderTransform = _reactionRingScale;
        Content = new Grid
        {
            Children =
            {
                _block,
                _reactionFlash,
                Centered(_reactionRing),
                Centered(_reaction),
            },
        };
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

    private static FrameworkElement Centered(FrameworkElement element)
    {
        element.HorizontalAlignment = HorizontalAlignment.Center;
        element.VerticalAlignment = VerticalAlignment.Center;
        element.IsHitTestVisible = false;
        return element;
    }

    /// <summary>Сердце при «Нравится», грустное лицо при «Не нравится»: появляется по центру блока и исчезает.</summary>
    public void ShowReaction(LikeStatus status)
    {
        var liked = status == LikeStatus.Like;
        if (!liked && status != LikeStatus.Dislike)
            return;
        _reactionIcon.Data = (Geometry)FindResource(liked ? "Icon.Favorite" : "Icon.SentimentSad");
        _reactionIcon.Fill = liked ? HeartBrush : SadBrush;
        // Владелец за секунду эффекта не замечал (01.11.2026): дольше, крупнее, блок вспыхивает цветом, сердце бьётся дважды.
        _reactionFlash.Background = _reactionIcon.Fill;
        var motion = SystemParameters.ClientAreaAnimation;
        if (_content is { } content)
            content.BeginAnimation(OpacityProperty, Timeline((0, 1, null), (140, 0.12, EaseOut), (1950, 0.12, null), (2200, 1, EaseIn)));
        _reactionFlash.BeginAnimation(OpacityProperty, liked
            ? Timeline((0, 0, null), (120, 0.4, EaseOut), (650, 0.16, EaseIn), (800, 0.34, EaseOut), (1400, 0.1, EaseIn), (2200, 0, EaseIn))
            : Timeline((0, 0, null), (200, 0.3, EaseOut), (2200, 0, EaseIn)));
        // С анимациями Windows значок улетает вверх за край блока: его рисует окно поверх панели.
        var flying = motion && Fly(liked);
        if (!flying)
            _reaction.BeginAnimation(OpacityProperty, Timeline((0, 0, null), (120, 1, EaseOut), (1850, 1, null), (2200, 0, EaseIn)));
        if (!motion)
            return;
        if (flying)
        {
            if (liked)
                Rings();
            return;
        }
        var scale = liked
            ? Timeline((0, 0.3, null), (260, 1.15, Pop), (420, 1, EaseOut), (650, 1, null), (800, 1.18, EaseOut), (1000, 1, EaseIn), (1850, 1, null), (2200, 1.2, EaseIn))
            : Timeline((0, 0.7, null), (240, 1, Pop));
        _reactionScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
        _reactionScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
        // Сердце на выходе всплывает. Лицо сначала мотает головой «нет», потом медленно опускается.
        _reactionMove.BeginAnimation(TranslateTransform.YProperty, liked
            ? Timeline((0, 0, null), (1850, 0, null), (2200, -5, EaseIn))
            : Timeline((0, -2, null), (900, -2, null), (2200, 6, EaseIn)));
        _reactionMove.BeginAnimation(TranslateTransform.XProperty, liked
            ? Timeline((0, 0, null))
            : Timeline((0, 0, null), (240, 0, null), (360, -3, EaseOut), (500, 3, EaseOut), (640, -2, EaseOut), (780, 0, EaseOut)));
        if (liked)
            Rings();
    }

    private void Rings()
    {
        _reactionRing.BeginAnimation(OpacityProperty, Timeline((0, 0.8, null), (600, 0, EaseOut), (650, 0.8, null), (1250, 0, EaseOut)));
        var ring = Timeline((0, 0.5, null), (600, 1.7, EaseOut), (650, 0.5, null), (1250, 1.7, EaseOut));
        _reactionRingScale.BeginAnimation(ScaleTransform.ScaleXProperty, ring);
        _reactionRingScale.BeginAnimation(ScaleTransform.ScaleYProperty, ring);
    }

    private bool Fly(bool liked)
    {
        if (Hwnd == IntPtr.Zero || !IsVisible)
            return false;
        try
        {
            if (_flight is null)
            {
                _flight = new ReactionFlightWindow();
                Closed += (_, _) => _flight?.Close();
            }
            return _flight.Fly(Hwnd, _reactionIcon.Data, _reactionIcon.Fill, liked);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Log.Info($"Полёт значка отметки не показан: {e.Message}");
            return false;
        }
    }

    private static readonly IEasingFunction EaseOut = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    private static readonly IEasingFunction EaseIn = Frozen(new CubicEase { EasingMode = EasingMode.EaseIn });
    private static readonly IEasingFunction Pop = Frozen(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.8 });

    private static T Frozen<T>(T easing) where T : Freezable, IEasingFunction
    {
        easing.Freeze();
        return easing;
    }

    // По окончании значение возвращается к обычному: значок снова прозрачен, полоски снова яркие.
    private static DoubleAnimationUsingKeyFrames Timeline(params (double Ms, double Value, IEasingFunction? Ease)[] frames)
    {
        var timeline = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var (ms, value, ease) in frames)
            timeline.KeyFrames.Add(new EasingDoubleKeyFrame(value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)), ease));
        return timeline;
    }

    // Ровное пятно под столбиками, к краю сходит на нет.
    private static RadialGradientBrush GlyphGlow(Color color) => new(
    [
        new GradientStop(color, 0),
        new GradientStop(color, 0.55),
        new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1),
    ]);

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
            if (_lava is not null)
                _lava.Running = value && _settings.GlassMotion && IsVisible && _lavaOpacity is not null;
        }
    }

    public AudioSpectrum? Audio
    {
        set
        {
            _audio = value;
            _visualizer.Audio = value;
        }
    }

    /// <summary>Как будет выглядеть блок в другом стиле: для подсказки у пунктов меню. Живой, с тем же звуком и цветами.</summary>
    public FrameworkElement CreatePreview(BarsMode mode)
    {
        var visualizer = new BarsVisualizer { Height = 22, VerticalAlignment = VerticalAlignment.Center, Audio = _audio };
        Paint(visualizer, mode);
        visualizer.Playing = true;
        var block = new Border
        {
            Width = WidthDip(_settings.BarsWidth, collapsed: false),
            Height = 40,
            CornerRadius = _block.CornerRadius,
            BorderThickness = _block.BorderThickness,
            BorderBrush = _block.BorderBrush,
            Background = _blockBrush,
            Child = visualizer,
        };
        Inset(visualizer, block, mode, _blockRadius);
        return new Border
        {
            Background = PreviewBackdrop,
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(6, 2, 6, 2),
            Child = block,
        };
    }

    private double _blockRadius = 6;

    // Своя лампа под размер блока в пикселях экрана: ширина лампы — по пропорциям блока, цвета и скорость — как у лампы виджета.
    private void FitLavaLayer()
    {
        var width = _lavaClip.ActualWidth;
        var height = _lavaClip.ActualHeight;
        if (_lavaOpacity is not { } opacity || width < 1 || height < 1)
        {
            StopLava();
            _lavaLayer.Visibility = Visibility.Collapsed;
            return;
        }
        var corner = _lavaClip.Tag is double c ? c : 0;
        var scale = VisualTreeHelper.GetDpi(_lavaClip).DpiScaleY;
        var density = height * scale / LavaSim.Height;
        var pixelWidth = (int)Math.Round(width * scale);
        if (_lava is null || Math.Abs(_lava.Bitmap.PixelWidth - pixelWidth) > 1 || Math.Abs(_lava.Bitmap.PixelHeight - height * scale) > 1)
        {
            StopLava();
            _lava = new LavaSurface(width * LavaSim.Height / height, density, seed: 5) { Beat = () => _visualizer.Beat, Follows = true };
            _lava.Show(_lavaLayer);
        }
        // Прозрачность и углы — в самих пикселях: без отдельного слоя окну дешевле перерисовываться 60 раз в секунду.
        _lava.Shape(opacity, corner * scale);
        _lavaLayer.Visibility = Visibility.Visible;
        var widget = LavaSurface.Widget;
        _lava.Speed = widget.Speed;
        _lava.SetColors(widget.Colors);
        _lava.Running = _playing && _settings.GlassMotion && IsVisible;
    }

    private void StopLava()
    {
        if (_lava is not null)
            _lava.Running = false;
    }

    // Лава — во весь блок, с его углами; полоскам нужны поля по бокам и высота 22. null — свёрнутая кнопка.
    private static void Inset(BarsVisualizer visualizer, Border block, BarsMode? mode, double radius)
    {
        var lava = mode == BarsMode.Lava;
        // Поля у полосок, а не у блока: слой лавы под ними занимает весь блок.
        block.Padding = new Thickness(0);
        visualizer.Margin = mode is null || lava ? new Thickness(0) : new Thickness(BlockPaddingDip, 0, BlockPaddingDip, 0);
        visualizer.Height = lava ? double.NaN : VisualizerHeight;
        visualizer.VerticalAlignment = lava ? VerticalAlignment.Stretch : VerticalAlignment.Center;
        visualizer.LavaCorner = Math.Max(0, radius - block.BorderThickness.Left);
    }

    private const double VisualizerHeight = 22;

    // Иначе таймер кадров погибшего окна крутился бы вечно и вместе с новым читал общий звук (аудит 31.10.2026).
    protected override void Release()
    {
        _visualizer.Stop();
        StopLava();
        foreach (var bar in _glyphBars)
            ((ScaleTransform)bar.RenderTransform).BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }

    public void ApplyLook(AppSettings settings, Color ink, BlockLook look)
    {
        _settings = settings;
        _block.CornerRadius = new CornerRadius(look.Theme.Radius);
        _reactionFlash.CornerRadius = _block.CornerRadius;
        _block.BorderThickness = new Thickness(look.Edge is null ? 0 : 1);
        _block.BorderBrush = look.Edge;
        _ink = ink;
        _collapsedGlyph.Background = GlyphGlow(ink == Colors.White ? Color.FromArgb(0x66, 0, 0, 0) : Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));
        // Почти прозрачный фон блока тоже ловит мышь: прозрачные пиксели прозрачного окна её пропускают.
        _collapsed = settings.BarsCollapsed;
        // Стекло блока без лавы; лава — отдельным слоем под полосками (у стиля «Лава» своя, во весь блок).
        (_blockBrush, _hoverBrush) = look.Plain;
        _block.Background = _block.IsMouseOver ? _hoverBrush : _blockBrush;
        _blockRadius = look.Theme.Radius;
        Inset(_visualizer, _block, _collapsed ? null : settings.BarsMode, _blockRadius);
        _lavaOpacity = !_collapsed && settings.BarsMode == BarsMode.Lava ? null : look.Lava;        var corner = Math.Max(0, _blockRadius - _block.BorderThickness.Left);
        _lavaClip.Tag = corner;
        FitLavaLayer();
        _content = _collapsed ? _collapsedGlyph : _visualizer;
        _blockBody.Children.Clear();
        _blockBody.Children.Add(_lavaClip);
        _blockBody.Children.Add(_content);
        _block.Child = _blockBody;
        _block.ToolTip = _collapsed ? "Вернуть размер визуализатора" : "Уменьшить визуализатор";
        UpdatePauseLook();
        ApplyColors();
    }

    /// <summary>Яркие цвета обложки новой песни (для палитры «Из обложки»).</summary>
    public void SetCoverColors(IReadOnlyList<Rgb> colors)
    {
        _coverColors = colors;
        if (_settings.BarsPalette == BarsPalette.Cover || _settings is { BarsMode: BarsMode.Lava, LavaPalette: LavaPalette.Cover })
            ApplyColors();
    }

    private void ApplyColors() => Paint(_visualizer, _settings.BarsMode);

    private void Paint(BarsVisualizer visualizer, BarsMode mode)
    {
        visualizer.SetOptions(BarsOptions.From(_settings));
        visualizer.SetLava(LavaPalettes.For(_settings, _coverColors), LavaPalettes.Speed(_settings));
        // Обложка серая или ещё не загрузилась: запасной цвет.
        var colors = _settings.BarsPalette switch
        {
            BarsPalette.Cover => _coverColors,
            BarsPalette.Custom => CoverColors.Parse(_settings.BarsCustomColors),
            _ => [],
        };
        if (colors.Count == 0)
        {
            visualizer.SetLook(CreateBrush(_settings.BarsPalette, _ink), mode, trafficLed: _settings.BarsPalette == BarsPalette.Mono);
            return;
        }
        var solid = new SolidColorBrush(Wpf(colors[0]));
        solid.Freeze();
        var stops = _settings.BarsPalette == BarsPalette.Custom
            ? ColorSpread.Parse(_settings.BarsCustomColors).Stops().Select(s => (Wpf(s.Color), s.Offset)).ToList()
            : colors.Select((c, i) => (Wpf(c), colors.Count > 1 ? (double)i / (colors.Count - 1) : 0)).ToList();
        visualizer.SetLook(solid, mode, stops);
    }

    private static Color Wpf(Rgb c) => Color.FromRgb(c.R, c.G, c.B);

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
            BarsPalette.Accent => Accent(),
            BarsPalette.Cover or BarsPalette.Custom => new LinearGradientBrush(Color.FromRgb(0xFF, 0x5C, 0x93), Color.FromRgb(0xFF, 0xB3, 0x5C), 90),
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
