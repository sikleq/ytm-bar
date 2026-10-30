using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Анимация «музыка играет» в пяти видах. Уровни берутся из звука колонок (<see cref="AudioSpectrum"/>),
/// а если звука нет или захват недоступен, двигаются случайно. На паузе всё опускается и таймер останавливается.
/// </summary>
public sealed class BarsVisualizer : FrameworkElement
{
    public const double BarWidth = 3;
    public const double Gap = 2;
    private const double IdleLevel = 0.1;
    private const double Attack = 0.6;
    private const double Release = 0.18;
    private const double WavePhaseStep = 0.3;
    private const int WaveSamples = 48;
    private const double DotSize = 3;
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(33);

    private readonly Random _random = new();
    private readonly DispatcherTimer _timer;
    private double[] _levels = [];
    private double[] _targets = [];
    private bool _playing;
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
    }

    public bool Playing
    {
        set
        {
            _playing = value;
            if (!_timer.IsEnabled)
                _timer.Start();
        }
    }

    /// <summary>null: без реакции на звук (случайная анимация).</summary>
    public AudioSpectrum? Audio
    {
        set => _audio = value;
    }

    public void SetLook(Brush brush, BarsMode mode)
    {
        _brush = brush;
        _pen = new Pen(brush, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        _pen.Freeze();
        _mode = mode;
        InvalidateVisual();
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
            _phase += WavePhaseStep;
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
        switch (_mode)
        {
            case BarsMode.BarsBottom: RenderBars(dc, fromBottom: true); break;
            case BarsMode.Wave: RenderWave(dc); break;
            case BarsMode.Spectrum: RenderSpectrum(dc); break;
            case BarsMode.Dots: RenderDots(dc); break;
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

    private void RenderDots(DrawingContext dc)
    {
        var rows = Math.Max(3, (int)((ActualHeight + 1) / (DotSize + 1)));
        for (var i = 0; i < _levels.Length; i++)
        {
            var lit = Math.Max(1, (int)Math.Round(rows * _levels[i]));
            var x = OffsetX + i * (BarWidth + Gap) + BarWidth / 2;
            for (var r = 0; r < lit; r++)
            {
                var y = ActualHeight - DotSize / 2 - r * (DotSize + 1);
                dc.DrawEllipse(_brush, null, new Point(x, y), DotSize / 2, DotSize / 2);
            }
        }
    }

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

    // Две синусоиды с разной частотой; размах берётся из средних уровней.
    private void RenderWave(DrawingContext dc)
    {
        var width = ActualWidth;
        var middle = ActualHeight / 2;
        var amplitude = (ActualHeight / 2 - 2) * _levels.Average();
        for (var wave = 0; wave < 2; wave++)
        {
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
