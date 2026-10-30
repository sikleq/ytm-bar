using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace YtmBar.Shell;

/// <summary>
/// Анимированные полоски «музыка играет». Это украшение: высоты случайные, звук не анализируется.
/// На паузе полоски плавно опускаются и таймер останавливается.
/// </summary>
public sealed class BarsVisualizer : FrameworkElement
{
    private const int BarCount = 8;
    private const double BarWidth = 3;
    private const double Gap = 2;
    private const double IdleLevel = 0.12;
    private const double Smoothing = 0.35;
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(40);

    private static readonly Brush BarBrush = CreateBrush();

    private readonly double[] _levels = Enumerable.Repeat(IdleLevel, BarCount).ToArray();
    private readonly double[] _targets = Enumerable.Repeat(IdleLevel, BarCount).ToArray();
    private readonly Random _random = new();
    private readonly DispatcherTimer _timer;
    private bool _playing;

    public BarsVisualizer()
    {
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = Frame };
        _timer.Tick += (_, _) => Step();
        Width = BarCount * BarWidth + (BarCount - 1) * Gap;
    }

    public bool Playing
    {
        get => _playing;
        set
        {
            _playing = value;
            if (!_timer.IsEnabled)
                _timer.Start();
        }
    }

    private void Step()
    {
        var settled = true;
        for (var i = 0; i < BarCount; i++)
        {
            if (_playing && _random.NextDouble() < 0.3)
                _targets[i] = 0.25 + _random.NextDouble() * 0.75;
            else if (!_playing)
                _targets[i] = IdleLevel;
            _levels[i] += (_targets[i] - _levels[i]) * Smoothing;
            settled &= Math.Abs(_levels[i] - _targets[i]) < 0.01;
        }
        InvalidateVisual();
        if (!_playing && settled)
            _timer.Stop();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var height = ActualHeight;
        for (var i = 0; i < BarCount; i++)
        {
            var h = Math.Max(BarWidth, height * _levels[i]);
            var rect = new Rect(i * (BarWidth + Gap), (height - h) / 2, BarWidth, h);
            dc.DrawRoundedRectangle(BarBrush, null, rect, BarWidth / 2, BarWidth / 2);
        }
    }

    private static Brush CreateBrush()
    {
        var brush = new LinearGradientBrush(Color.FromRgb(0xFF, 0x5C, 0x93), Color.FromRgb(0xFF, 0xB3, 0x5C), 90);
        brush.Freeze();
        return brush;
    }
}
