using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Анимация «музыка играет» в восьми стилях. Уровни берутся из звука колонок (<see cref="AudioSpectrum"/>),
/// а если звука нет или захват недоступен, двигаются случайно. На паузе всё опускается и таймер останавливается.
/// </summary>
public sealed class BarsVisualizer : FrameworkElement
{
    private const double BarWidth = 3;
    private const double Gap = 2;
    private const double IdleLevel = 0.1;
    private const double Attack = 0.6;
    private const double Release = 0.3;
    private const double WavePhaseStep = 0.3;
    // Тихо волна еле ползёт, в громком месте бежит быстрее средней скорости.
    private const double WaveCalmSpeed = 0.35;
    private const double WaveLoudSpeed = 1.9;
    private const double WaveLowShare = 1.0 / 3;
    private const int WaveSamples = 48;
    private const double MirrorOpacity = 0.4;
    private const double LedWidth = 4;
    private const double LedGap = 2;
    private const double LedSegment = 3;
    private const double LedOffOpacity = 0.1;
    private const double PixelSize = 3;
    private const int ScopeSamples = 96;
    private const double ScopeCycles = 6;
    private const double ScopeAxisOpacity = 0.15;
    private static readonly Brush LedGreen = Frozen(Color.FromRgb(0x5E, 0xE0, 0x7A));
    private static readonly Brush LedYellow = Frozen(Color.FromRgb(0xFF, 0xC9, 0x4A));
    private static readonly Brush LedRed = Frozen(Color.FromRgb(0xFF, 0x4F, 0x4F));
    private Pen _thinPen = new(Brushes.White, 1.5);
    private IReadOnlyList<(Color Color, double Offset)>? _spread;
    private double _spreadWidth = -1;

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(33);

    private readonly Random _random = new();
    private readonly DispatcherTimer _timer;
    private double[] _levels = [];
    private double[] _targets = [];
    private bool _playing;
    private bool _stopped;
    private double _phase;
    private Brush _brush = Brushes.White;
    private Pen _pen = new(Brushes.White, 2);
    private BarsMode _mode = BarsMode.Bars;
    private AudioSpectrum? _audio;

    public BarsVisualizer()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = Frame };
        _timer.Tick += (_, _) => Step();
        SizeChanged += (_, _) => Resize();
        // Полоски свёрнуты или скрыты: считать и рисовать незачем. Развернули: продолжают сами.
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && !_stopped)
                _timer.Start();
        };
    }

    public bool Playing
    {
        set
        {
            _playing = value;
            _stopped = false;
            if (!_timer.IsEnabled)
                _timer.Start();
        }
    }

    /// <summary>Остановить отрисовку насовсем: окно полосок закрыто.</summary>
    public void Stop()
    {
        _playing = false;
        _stopped = true;
        _audio = null;
        _timer.Stop();
    }

    /// <summary>null: без реакции на звук (случайная анимация).</summary>
    public AudioSpectrum? Audio
    {
        set => _audio = value;
    }

    /// <param name="spread">
    /// Несколько цветов слева направо по всей ширине, Offset 0..1 (свои цвета, цвета обложки): тогда каждая полоска своего цвета,
    /// а <paramref name="brush"/> не используется.
    /// </param>
    public void SetLook(Brush brush, BarsMode mode, IReadOnlyList<(Color Color, double Offset)>? spread = null)
    {
        _spread = spread is { Count: > 1 } ? spread : null;
        _spreadWidth = -1;
        SetPaint(brush);
        _mode = mode;
        InvalidateVisual();
    }

    private void SetPaint(Brush brush)
    {
        _brush = brush;
        _pen = new Pen(brush, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        _pen.Freeze();
        _thinPen = new Pen(brush, 1.5) { LineJoin = PenLineJoin.Round };
        _thinPen.Freeze();
    }

    // Градиент «слева направо» задаётся в пикселях всей ширины: кисть в долях ширины каждой фигуры
    // покрасила бы каждую полоску всеми цветами сразу.
    private void EnsureSpreadPaint()
    {
        if (_spread is not { } points || _spreadWidth == ActualWidth)
            return;
        _spreadWidth = ActualWidth;
        var stops = new GradientStopCollection(points.Select(p => new GradientStop(p.Color, p.Offset)));
        var brush = new LinearGradientBrush(stops, new Point(0, 0), new Point(Math.Max(1, ActualWidth), 0))
        {
            MappingMode = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        SetPaint(brush);
    }

    private int BandCount => Math.Max(4, (int)((ActualWidth + Gap) / (BarWidth + Gap)));

    private void Resize()
    {
        var count = BandCount;
        if (count == _levels.Length)
            return;
        _levels = Enumerable.Repeat(IdleLevel, count).ToArray();
        _targets = Enumerable.Repeat(IdleLevel, count).ToArray();
        InvalidateVisual();
    }

    private void Step()
    {
        if (!IsVisible)
        {
            _timer.Stop();
            return;
        }
        if (_levels.Length == 0)
            Resize();
        if (!_playing)
            Array.Fill(_targets, IdleLevel);
        else if (_audio is null || !_audio.TryGetLevels(_targets))
            RandomTargets();
        else
            for (var i = 0; i < _targets.Length; i++)
                _targets[i] = Math.Max(IdleLevel, _targets[i]);

        var settled = true;
        for (var i = 0; i < _levels.Length; i++)
        {
            // Быстрый подъём и плавный спад, как у стрелочных индикаторов.
            var k = _targets[i] > _levels[i] ? Attack : Release;
            _levels[i] += (_targets[i] - _levels[i]) * k;
            settled &= Math.Abs(_levels[i] - _targets[i]) < 0.01;
        }
        if (_playing)
            _phase += WavePhaseStep * (WaveCalmSpeed + WaveLoudSpeed * _levels.Average());
        InvalidateVisual();
        if (!_playing && settled)
            _timer.Stop();
    }

    private void RandomTargets()
    {
        for (var i = 0; i < _targets.Length; i++)
            if (_random.NextDouble() < 0.3)
                _targets[i] = 0.25 + _random.NextDouble() * 0.75;
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_levels.Length == 0)
            return;
        EnsureSpreadPaint();
        switch (_mode)
        {
            case BarsMode.BarsBottom: RenderBars(dc, fromBottom: true); break;
            case BarsMode.Wave: RenderWave(dc); break;
            case BarsMode.Spectrum: RenderSpectrum(dc); break;
            case BarsMode.Mirror: RenderMirror(dc); break;
            case BarsMode.Led: RenderLed(dc); break;
            case BarsMode.Pixel: RenderPixel(dc); break;
            case BarsMode.Scope: RenderScope(dc); break;
            default: RenderBars(dc, fromBottom: false); break;
        }
    }

    // Столбики по центру ширины окна: лишние доли пикселя уходят в отступы по краям.
    private double OffsetX => (ActualWidth - (_levels.Length * (BarWidth + Gap) - Gap)) / 2;

    private void RenderBars(DrawingContext dc, bool fromBottom)
    {
        var height = ActualHeight;
        for (var i = 0; i < _levels.Length; i++)
        {
            var h = Math.Max(BarWidth, height * _levels[i]);
            var y = fromBottom ? height - h : (height - h) / 2;
            dc.DrawRoundedRectangle(_brush, null, new Rect(OffsetX + i * (BarWidth + Gap), y, BarWidth, h), BarWidth / 2, BarWidth / 2);
        }
    }

    // Столбики растут вверх от середины, под серединой — их бледное отражение.
    private void RenderMirror(DrawingContext dc)
    {
        var middle = ActualHeight / 2;
        for (var i = 0; i < _levels.Length; i++)
        {
            var h = Math.Max(1, (middle - 1) * _levels[i]);
            var x = OffsetX + i * (BarWidth + Gap);
            dc.DrawRectangle(_brush, null, new Rect(x, middle - 0.5 - h, BarWidth, h));
            dc.PushOpacity(MirrorOpacity);
            dc.DrawRectangle(_brush, null, new Rect(x, middle + 0.5, BarWidth, h));
            dc.Pop();
        }
    }

    // Сегменты снизу вверх: нижние зелёные, выше жёлтые, верхние красные; погасшие едва видны.
    private void RenderLed(DrawingContext dc)
    {
        var columns = Math.Max(4, (int)((ActualWidth + LedGap) / (LedWidth + LedGap)));
        var offset = (ActualWidth - (columns * (LedWidth + LedGap) - LedGap)) / 2;
        var rows = Math.Max(3, (int)((ActualHeight + 1) / (LedSegment + 1)));
        for (var c = 0; c < columns; c++)
        {
            var lit = (int)Math.Round(rows * LevelAt((double)c / columns));
            for (var r = 0; r < rows; r++)
            {
                var rect = new Rect(offset + c * (LedWidth + LedGap), ActualHeight - (r + 1) * (LedSegment + 1) + 1, LedWidth, LedSegment);
                if (r < lit)
                    dc.DrawRectangle(LedBrush(r, rows), null, rect);
                else
                {
                    dc.PushOpacity(LedOffOpacity);
                    dc.DrawRectangle(_brush, null, rect);
                    dc.Pop();
                }
            }
        }
    }

    private static Brush LedBrush(int row, int rows) =>
        row >= rows - 1 ? LedRed : row >= rows * 0.6 ? LedYellow : LedGreen;

    // Квадратные пиксели столбиками снизу, цвет — из выбранной палитры.
    private void RenderPixel(DrawingContext dc)
    {
        var columns = Math.Max(4, (int)((ActualWidth + 1) / (PixelSize + 1)));
        var offset = (ActualWidth - (columns * (PixelSize + 1) - 1)) / 2;
        var rows = Math.Max(3, (int)((ActualHeight + 1) / (PixelSize + 1)));
        for (var c = 0; c < columns; c++)
        {
            var lit = Math.Max(1, (int)Math.Round(rows * LevelAt((double)c / columns)));
            for (var r = 0; r < lit; r++)
                dc.DrawRectangle(_brush, null,
                    new Rect(offset + c * (PixelSize + 1), ActualHeight - (r + 1) * (PixelSize + 1) + 1, PixelSize, PixelSize));
        }
    }

    // Линия осциллографа: синусоида, размах в каждой точке — уровень ближайшей полосы.
    private void RenderScope(DrawingContext dc)
    {
        var width = ActualWidth;
        var middle = ActualHeight / 2;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            for (var s = 0; s <= ScopeSamples; s++)
            {
                var t = (double)s / ScopeSamples;
                var amplitude = (middle - 2) * LevelAt(t) * Math.Sin(Math.PI * t);
                var point = new Point(width * t, middle + amplitude * Math.Sin(t * ScopeCycles * 2 * Math.PI + _phase * 2));
                if (s == 0)
                    ctx.BeginFigure(point, false, false);
                else
                    ctx.LineTo(point, true, true);
            }
        }
        geometry.Freeze();
        dc.PushOpacity(ScopeAxisOpacity);
        dc.DrawLine(_thinPen, new Point(0, middle), new Point(width, middle));
        dc.Pop();
        dc.DrawGeometry(null, _thinPen, geometry);
    }

    /// <summary>Уровень в доле ширины 0..1 (для видов, у которых своё число столбцов).</summary>
    private double LevelAt(double fraction) =>
        _levels[Math.Clamp((int)(fraction * _levels.Length), 0, _levels.Length - 1)];

    // Плавная кривая через уровни полос, залитая до низа.
    private void RenderSpectrum(DrawingContext dc)
    {
        var width = ActualWidth;
        var height = ActualHeight;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(0, height), true, true);
            for (var s = 0; s <= WaveSamples; s++)
            {
                var t = (double)s / WaveSamples * (_levels.Length - 1);
                var i = (int)Math.Floor(t);
                var j = Math.Min(i + 1, _levels.Length - 1);
                var f = t - i;
                var smooth = f * f * (3 - 2 * f);
                var level = _levels[i] + (_levels[j] - _levels[i]) * smooth;
                ctx.LineTo(new Point(width * s / WaveSamples, height - (height - 2) * level), true, true);
            }
            ctx.LineTo(new Point(width, height), true, true);
        }
        geometry.Freeze();
        dc.PushOpacity(0.85);
        dc.DrawGeometry(_brush, null, geometry);
        dc.Pop();
    }

    // Две синусоиды с разной частотой: первая качается от низких частот (удары), вторая от остальных (голос, гитары).
    // Размах от среднего по всем полосам почти не менялся, волна шла ровно, сколько бы ни гремела песня.
    private void RenderWave(DrawingContext dc)
    {
        var width = ActualWidth;
        var middle = ActualHeight / 2;
        var lowBands = Math.Max(1, (int)(_levels.Length * WaveLowShare));
        for (var wave = 0; wave < 2; wave++)
        {
            var bands = wave == 0 ? _levels.Take(lowBands) : _levels.Skip(lowBands);
            var amplitude = (ActualHeight / 2 - 2) * bands.Max();
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                for (var s = 0; s <= WaveSamples; s++)
                {
                    var t = (double)s / WaveSamples;
                    // Края прижаты к середине, чтобы волна не обрывалась.
                    var envelope = Math.Sin(Math.PI * t);
                    var y = middle + amplitude * envelope * Math.Sin(t * Math.PI * (3 + wave * 1.5) + _phase * (1 + wave * 0.4));
                    var point = new Point(width * t, y);
                    if (s == 0)
                        ctx.BeginFigure(point, false, false);
                    else
                        ctx.LineTo(point, true, true);
                }
            }
            geometry.Freeze();
            dc.PushOpacity(wave == 0 ? 1 : 0.5);
            dc.DrawGeometry(null, _pen, geometry);
            dc.Pop();
        }
    }
}
