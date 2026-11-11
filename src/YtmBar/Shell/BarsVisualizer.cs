using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Анимация «музыка играет» в восьми стилях. Уровни берутся из звука колонок (<see cref="AudioSpectrum"/>),
/// а если звука нет или захват недоступен, двигаются случайно. На паузе всё опускается и таймер останавливается.
/// Приёмы взяты у известных анализаторов (cava, Winamp, audioMotion): падение с ускорением, пики над полосами,
/// сглаживание соседей, яркость по высоте, полосы точно по пикселям экрана, настоящая форма звука у осциллографа.
/// </summary>
public sealed class BarsVisualizer : FrameworkElement
{
    private BarsOptions _options = BarsOptions.Default;
    private double BarWidth => _options.BarWidth;
    private double Gap => _options.Gap;
    private double LedWidth => _options.BarWidth + 1;
    private const double IdleLevel = 0.08;
    private const double WavePhasePerSecond = 9;
    // Тихо волна еле ползёт, в громком месте бежит быстрее средней скорости.
    private const double WaveCalmSpeed = 0.35;
    private const double WaveLoudSpeed = 1.9;
    private const int WaveSamples = 48;
    private const double LedGap = 2;
    private const double LedSegment = 3;
    private const double LedOffOpacity = 0.12;
    // Огни на тишине не гаснут совсем: видно, что блок на месте.
    private const double GlowRestOpacity = 0.12;
    // Высота тлеющей кромки у «Искр».
    private const double EmberHeight = 5;
    private const double PeakCap = 1.5;
    private const double ScopeAxisOpacity = 0.15;
    private const double GlowOpacity = 0.22;
    private const double GlowThickness = 4;
    // Случайная анимация без звука: сколько раз в секунду полоса выбирает новую высоту.
    private const double RandomChangesPerSecond = 9;
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);
    private static readonly Brush LedGreen = Frozen(Color.FromRgb(0x5E, 0xE0, 0x7A));
    private static readonly Brush LedYellow = Frozen(Color.FromRgb(0xFF, 0xC9, 0x4A));
    private static readonly Brush LedRed = Frozen(Color.FromRgb(0xFF, 0x4F, 0x4F));

    private readonly Random _random = new();
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private readonly BarsMotion _motion = new();
    private readonly Sparks _sparks;
    private double[] _targets = [];
    private double[] _scope = [];
    private double _scopeGain = 4;
    private bool _scopeLive;
    private bool _playing;
    private bool _stopped;
    private double _phase;
    private Brush _brush = Brushes.White;
    private Pen _pen = new(Brushes.White, 2);
    private Pen _thinPen = new(Brushes.White, 1.5);
    private Pen _glowPen = new(Brushes.White, GlowThickness);
    private IReadOnlyList<(Color Color, double Offset)>? _spread;
    private double _spreadWidth = -1;
    private BarsMode _mode = BarsMode.Bars;
    private AudioSpectrum? _audio;
    private Masks? _masks;
    private bool _trafficLed;
    private double _scale = 1;
    // Лава: своя лампа под размер блока, свой таймер кадров (LavaSurface); таймер полосок ей не нужен.
    private LavaSurface? _lava;
    private ImageBrush? _lavaBrush;
    private LavaColors? _lavaColors;
    private double _lavaSpeed = 1;

    public BarsVisualizer()
    {
        _sparks = new Sparks(_random);
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = Frame };
        _timer.Tick += (_, _) => Step();
        SizeChanged += (_, _) => Resize();
        // Полоски свёрнуты или скрыты: считать и рисовать незачем. Развернули: продолжают сами.
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && !_stopped)
                Start();
            UpdateLava();
        };
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>Кадр полосок посчитан: лава под ними рисует свой в тот же кадр (<see cref="LavaSurface.Follows"/>).</summary>
    public event Action? Stepped;

    public bool Playing
    {
        set
        {
            _playing = value;
            _stopped = false;
            Start();
            UpdateLava();
        }
    }

    private void Start()
    {
        if (_timer.IsEnabled)
            return;
        _clock.Restart();
        _timer.Start();
    }

    /// <summary>Остановить отрисовку насовсем: окно полосок закрыто.</summary>
    public void Stop()
    {
        _playing = false;
        _stopped = true;
        _audio = null;
        _timer.Stop();
        UpdateLava();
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
    /// <param name="trafficLed">Сегменты LED зелёные, жёлтые и красные (цвет «как текст панели»), а не в цвет полосок.</param>
    /// <summary>Толщина полос, чувствительность, пики, свечение (раздел «Визуализатор» во вкладке настроек).</summary>
    public void SetOptions(BarsOptions options)
    {
        if (options == _options)
            return;
        _options = options;
        Resize();
        Redraw();
    }

    public void SetLook(Brush brush, BarsMode mode, IReadOnlyList<(Color Color, double Offset)>? spread = null, bool trafficLed = false)
    {
        _trafficLed = trafficLed;
        _spread = spread is { Count: > 1 } ? spread : null;
        _spreadWidth = -1;
        SetPaint(brush);
        _mode = mode;
        UpdateLava();
        Redraw();
    }

    private void SetPaint(Brush brush)
    {
        _waveColumns = null;
        _fadedBrushes.Clear();
        _fadedPens.Clear();
        _brush = brush;
        _pen = RoundPen(brush, 1.8);
        _thinPen = RoundPen(brush, 1.4);
        _glowPen = RoundPen(brush, GlowThickness);
    }

    private static Pen RoundPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        pen.Freeze();
        return pen;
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

    /// <summary>Бас 0..1: средний уровень нижней четверти полос, пока играет музыка. Под него подпрыгивает лава.</summary>
    public double Beat
    {
        get
        {
            if (!_playing || _motion.Count == 0)
                return 0;
            var levels = _motion.Levels;
            var low = Math.Max(1, levels.Length / 4);
            var sum = 0.0;
            for (var i = 0; i < low; i++)
                sum += levels[i];
            return Math.Clamp((sum / low - BeatFloor) / (1 - BeatFloor), 0, 1);
        }
    }

    // Ниже этого уровня полосы просто «дышат»: лава от тихого фона не дёргается.
    private const double BeatFloor = 0.2;

    /// <summary>Цвета и скорость стиля «Лава».</summary>
    public void SetLava(LavaColors colors, double speed)
    {
        _lavaColors = colors;
        _lavaSpeed = speed;
        UpdateLava();
    }

    // Лампа живёт, только пока выбран стиль «Лава» и блок виден; ширина лампы — по блоку при высоте 40.
    private void UpdateLava()
    {
        if (_mode != BarsMode.Lava || ActualWidth < 1 || ActualHeight < 1)
        {
            if (_lava is not null)
                _lava.Running = false;
            _lava = null;
            _lavaBrush = null;
            return;
        }
        var width = ActualWidth * LavaSim.Height / ActualHeight;
        if (_lava is null || Math.Abs(_lava.Bitmap.PixelWidth - Math.Round(width * 2)) > 1)
        {
            if (_lava is not null)
                _lava.Running = false;
            _lava = new LavaSurface(width);
            // Кистью, а не самой картинкой: кисть со связью на картинку никто не заморозит (см. LavaSurface.CreateBrush).
            _lavaBrush = _lava.CreateBrush(1, ActualWidth / ActualHeight);
            _lava.Beat = () => Beat;
            Redraw();
        }
        _lava.Speed = _lavaSpeed;
        _lava.SetColors(_lavaColors ?? LavaPalettes.FromCover([]));
        _lava.Running = _playing && !_stopped && IsVisible;
    }

    private void Resize()
    {
        UpdateLava();
        var count = BandCount;
        _masks = null;
        if (count == _motion.Count)
            return;
        _motion.Resize(count, IdleLevel);
        _targets = Enumerable.Repeat(IdleLevel, count).ToArray();
        Redraw();
    }

    private void Step()
    {
        if (!IsVisible)
        {
            _timer.Stop();
            return;
        }
        if (_motion.Count == 0)
            Resize();
        var seconds = _clock.Elapsed.TotalSeconds;
        _clock.Restart();
        FillTargets(seconds);
        var settled = _motion.Step(_targets, seconds);
        if (_mode == BarsMode.Scope)
            StepScope(seconds);
        if (_mode == BarsMode.Sparks)
        {
            _sparks.Step(_playing ? _motion.Levels : [], seconds);
            settled &= _sparks.Items.Count == 0;
        }
        else if (_sparks.Items.Count > 0)
        {
            _sparks.Clear();
        }
        if (_playing)
            _phase += WavePhasePerSecond * seconds * (WaveCalmSpeed + WaveLoudSpeed * Average(_motion.Levels));
        Redraw();
        Stepped?.Invoke();
        if (CanSleep(_playing, settled, _mode, _scopeLive))
            _timer.Stop();
    }

    /// <summary>
    /// Можно ли остановить кадры. Линия осциллографа держит кадры, только пока он выбран: после смены стиля на паузе
    /// её отметка оставалась бы «живой», и таймер крутился бы 60 раз в секунду без звука.
    /// </summary>
    public static bool CanSleep(bool playing, bool settled, BarsMode mode, bool scopeLive) =>
        mode == BarsMode.Lava || !playing && settled && (mode != BarsMode.Scope || !scopeLive);

    private void FillTargets(double seconds)
    {
        if (!_playing)
            Array.Fill(_targets, IdleLevel);
        else if (_audio is null || !_audio.TryGetLevels(_targets))
            RandomTargets(seconds);
        else
            for (var i = 0; i < _targets.Length; i++)
                _targets[i] = Math.Max(IdleLevel, _options.Amplify(_targets[i]));
        // Холмы вместо частокола — для стилей, где важна общая форма, а не каждая полоса.
        if (_mode is BarsMode.Bars or BarsMode.Spectrum or BarsMode.Glow)
            BarsMotion.Spread(_targets);
    }

    private static double Average(ReadOnlySpan<double> values)
    {
        var sum = 0.0;
        foreach (var v in values)
            sum += v;
        return values.Length == 0 ? 0 : sum / values.Length;
    }

    private void RandomTargets(double seconds)
    {
        var chance = RandomChangesPerSecond * seconds;
        for (var i = 0; i < _targets.Length; i++)
            if (_random.NextDouble() < chance)
                _targets[i] = 0.2 + _random.NextDouble() * 0.7;
    }

    // Осциллограф: точки формы звука, громкость подстраивается сама (быстро вниз, медленно вверх), линия гаснет на паузе.
    private void StepScope(double seconds)
    {
        var count = Math.Max(8, (int)(ActualWidth / 2));
        if (_scope.Length != count)
            _scope = new double[count];
        if (_playing && _audio is not null && _audio.TryGetWaveform(_scope, out var peak))
        {
            var wanted = peak > 0.002 ? 0.85 / peak : _scopeGain;
            _scopeGain = wanted < _scopeGain ? wanted : _scopeGain + (wanted - _scopeGain) * Math.Min(1, seconds * 2);
            _scopeGain = Math.Clamp(_scopeGain, 1, 60);
            _scopeLive = true;
            return;
        }
        // Звука нет: синусоида по уровням полос, как раньше, и плавно к прямой линии на паузе.
        var settled = true;
        for (var s = 0; s < _scope.Length; s++)
        {
            var t = (double)s / (_scope.Length - 1);
            var target = _playing ? LevelAt(t) * Math.Sin(t * 12 * Math.PI + _phase * 2) / _scopeGain : 0;
            _scope[s] += (target - _scope[s]) * Math.Min(1, seconds * 12);
            settled &= Math.Abs(_scope[s]) < 0.001 || _playing;
        }
        _scopeLive = !settled;
    }

    // Кадр рисуется в готовый рисунок, а не через InvalidateVisual: тот заодно сбрасывает раскладку, и 60 раз в секунду
    // весь поток окон пересчитывал раскладку, а скрытое окно сайта (WebView2) каждый раз получало свои границы заново
    // межпроцессным вызовом (профиль 11.11.2026: ~5% нагрузки программы). Новый рисунок в DrawingGroup раскладку не трогает.
    private readonly DrawingGroup _drawing = new();

    protected override void OnRender(DrawingContext dc)
    {
        Redraw();
        dc.DrawDrawing(_drawing);
    }


    private void Redraw()
    {
        PerfProbe.BarsFrames++;
        using var dc = _drawing.Open();
        Draw(dc);
    }

    private void Draw(DrawingContext dc)
    {
        if (_motion.Count == 0 || ActualWidth < 1 || ActualHeight < 1)
            return;
        EnsureSpreadPaint();
        _masks ??= new Masks(ActualHeight);
        _scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        switch (_mode)
        {
            case BarsMode.BarsBottom: RenderEqualizer(dc); break;
            case BarsMode.Wave: RenderWave(dc); break;
            case BarsMode.Spectrum: RenderSpectrum(dc); break;
            case BarsMode.Led: RenderLed(dc); break;
            case BarsMode.Scope: RenderScope(dc); break;
            case BarsMode.Glow: RenderGlow(dc); break;
            case BarsMode.Sparks: RenderSparks(dc); break;
            case BarsMode.Lava: RenderLava(dc); break;
            default: RenderBars(dc); break;
        }
    }

    // Края полос — ровно на пикселях экрана: дробные отступы размывали трёхпиксельные столбики в серые полосы.
    private double Snap(double dip)
    {
        return Math.Round(dip * _scale) / _scale;
    }

    private double BarX(int i, int count, double barWidth, double gap) =>
        Snap((ActualWidth - (count * (barWidth + gap) - gap)) / 2 + i * (barWidth + gap));

    // Капсулы от середины; холмы по соседям, середина ярче концов.
    private void RenderBars(DrawingContext dc)
    {
        var levels = _motion.Levels;
        var height = ActualHeight;
        dc.PushOpacityMask(_masks!.Center);
        for (var i = 0; i < levels.Length; i++)
        {
            var h = Snap(Math.Max(BarWidth, height * levels[i]));
            var y = Snap((height - h) / 2);
            dc.DrawRoundedRectangle(_brush, null, new Rect(BarX(i, levels.Length, BarWidth, Gap), y, BarWidth, h), BarWidth / 2, BarWidth / 2);
        }
        dc.Pop();
    }

    // Столбики снизу с пиками, которые задерживаются наверху и падают медленнее.
    private void RenderEqualizer(DrawingContext dc)
    {
        var levels = _motion.Levels;
        var peaks = _motion.Peaks;
        var height = ActualHeight;
        var room = height - PeakCap - 1;
        dc.PushOpacityMask(_masks!.Rising);
        for (var i = 0; i < levels.Length; i++)
        {
            var x = BarX(i, levels.Length, BarWidth, Gap);
            var h = Snap(Math.Max(1, room * levels[i]));
            dc.DrawRoundedRectangle(_brush, null, new Rect(x, height - h, BarWidth, h + 1), 1, 1);
        }
        dc.Pop();
        for (var i = 0; i < peaks.Length; i++)
        {
            if (!_options.Peaks || peaks[i] <= IdleLevel + 0.02)
                continue;
            var y = Snap(height - room * peaks[i] - PeakCap - 1);
            dc.DrawRectangle(_brush, null, new Rect(BarX(i, peaks.Length, BarWidth, Gap), y, BarWidth, PeakCap));
        }
    }

    // Огни: высота не меняется, громкость — это яркость, как у ламп на пульте. Тихая полоса едва тлеет, громкая горит.
    // Картинка лампы меняется сама: перерисовывать элемент на каждом кадре не нужно.
    private void RenderLava(DrawingContext dc)
    {
        if (_lavaBrush is null)
            return;
        dc.DrawRoundedRectangle(_lavaBrush, null, new Rect(0, 0, ActualWidth, ActualHeight), LavaCorner, LavaCorner);
    }

    /// <summary>Скругление лавы: она занимает весь блок, и углы повторяют углы блока.</summary>
    public double LavaCorner { get; set; } = 6;

    private void RenderGlow(DrawingContext dc)
    {
        var levels = _motion.Levels;
        var height = ActualHeight;
        for (var i = 0; i < levels.Length; i++)
        {
            var x = BarX(i, levels.Length, BarWidth, Gap);
            var light = Math.Pow(Math.Clamp((levels[i] - IdleLevel) / (1 - IdleLevel), 0, 1), 1.4);
            var brush = Faded(_brush, GlowRestOpacity + (1 - GlowRestOpacity) * light);
            dc.DrawRoundedRectangle(brush, null, new Rect(x, 0, BarWidth, height), BarWidth / 2, BarWidth / 2);
        }
    }

    // Искры: тлеющая кромка внизу, с неё взлетают точки и гаснут на лету.
    private void RenderSparks(DrawingContext dc)
    {
        var levels = _motion.Levels;
        var width = ActualWidth;
        var height = ActualHeight;
        dc.PushOpacityMask(_masks!.Rising);
        for (var i = 0; i < levels.Length; i++)
        {
            var h = Snap(Math.Max(1, EmberHeight * levels[i]));
            dc.DrawRoundedRectangle(_brush, null, new Rect(BarX(i, levels.Length, BarWidth, Gap), height - h, BarWidth, h), 1, 1);
        }
        dc.Pop();
        foreach (var spark in _sparks.Items)
        {
            var r = spark.Size / 2;
            var center = new Point(width * spark.X, height - EmberHeight - (height - EmberHeight) * spark.Y);
            dc.DrawEllipse(Faded(_brush, spark.Glow), null, center, r, r);
        }
    }

    // Сегменты снизу вверх, нижние тусклее; верхний зажжённый держится пиком. С цветом «как текст панели» — светофор.
    private void RenderLed(DrawingContext dc)
    {
        var columns = Math.Max(4, (int)((ActualWidth + LedGap) / (LedWidth + LedGap)));
        var rows = Math.Max(3, (int)((ActualHeight + 1) / (LedSegment + 1)));
        var top = Snap((ActualHeight - (rows * (LedSegment + 1) - 1)) / 2);
        var traffic = _trafficLed;
        for (var c = 0; c < columns; c++)
        {
            var fraction = (double)c / columns;
            var lit = (int)Math.Round(rows * LevelAt(fraction));
            var peak = Math.Min(rows - 1, (int)Math.Round(rows * PeakAt(fraction)) - 1);
            var x = BarX(c, columns, LedWidth, LedGap);
            for (var r = 0; r < rows; r++)
            {
                var rect = new Rect(x, top + (rows - 1 - r) * (LedSegment + 1), LedWidth, LedSegment);
                var on = r < lit || _options.Peaks && r == peak && peak > 0;
                var opacity = on ? 0.55 + 0.45 * (r + 1) / rows : LedOffOpacity;
                dc.DrawRoundedRectangle(Faded(traffic && on ? LedBrush(r, rows) : _brush, opacity), null, rect, 0.8, 0.8);
            }
        }
    }

    private static Brush LedBrush(int row, int rows) =>
        row >= rows - 1 ? LedRed : row >= rows * 0.6 ? LedYellow : LedGreen;

    // Настоящая форма звука, как на экране осциллографа: тонкая линия с мягким свечением, у краёв сходит к оси.
    private void RenderScope(DrawingContext dc)
    {
        var width = ActualWidth;
        var middle = ActualHeight / 2;
        dc.DrawLine(Faded(_thinPen, ScopeAxisOpacity), new Point(0, Snap(middle) + 0.5), new Point(width, Snap(middle) + 0.5));
        if (_scope.Length < 2)
            return;
        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            for (var s = 0; s < _scope.Length; s++)
            {
                var t = (double)s / (_scope.Length - 1);
                var y = middle - (middle - 2) * Math.Clamp(_scope[s] * _scopeGain, -1, 1) * Math.Sin(Math.PI * t);
                var point = new Point(width * t, y);
                if (s == 0)
                    ctx.BeginFigure(point, false, false);
                else
                    ctx.LineTo(point, true, true);
            }
        }
        geometry.Freeze();
        DrawGlowing(dc, geometry, _thinPen, 1);
    }

    private void DrawGlowing(DrawingContext dc, Geometry geometry, Pen pen, double opacity)
    {
        if (_options.Glow)
            dc.DrawGeometry(null, Faded(_glowPen, GlowOpacity * opacity), geometry);
        dc.DrawGeometry(null, Faded(pen, opacity), geometry);
    }

    // Прозрачность — в самой кисти, а не PushOpacity: PushOpacity WPF рисует через отдельный временный слой, и «Волна» с шестью
    // такими слоями на кадр тратила на окно 64×48 около 4 млн тактов процессора за кадр (замер 11.11.2026). Для одной фигуры
    // картинка та же. Кисти копятся по уровню прозрачности: новая кисть на каждом кадре заново считала бы градиент обложки.
    private const int FadeLevels = 64;
    private readonly Dictionary<(Brush, int), Brush> _fadedBrushes = [];
    private readonly Dictionary<(Pen, int), Pen> _fadedPens = [];

    private Brush Faded(Brush brush, double opacity)
    {
        var level = (int)Math.Round(Math.Clamp(opacity, 0, 1) * FadeLevels);
        if (level == FadeLevels)
            return brush;
        if (!_fadedBrushes.TryGetValue((brush, level), out var faded))
        {
            faded = brush.Clone();
            faded.Opacity = brush.Opacity * level / FadeLevels;
            faded.Freeze();
            _fadedBrushes[(brush, level)] = faded;
        }
        return faded;
    }

    private Pen Faded(Pen pen, double opacity)
    {
        var level = (int)Math.Round(Math.Clamp(opacity, 0, 1) * FadeLevels);
        if (level == FadeLevels)
            return pen;
        if (!_fadedPens.TryGetValue((pen, level), out var faded))
        {
            faded = pen.Clone();
            faded.Brush = Faded(pen.Brush, (double)level / FadeLevels);
            faded.Freeze();
            _fadedPens[(pen, level)] = faded;
        }
        return faded;
    }

    /// <summary>Уровень в доле ширины 0..1 (для видов, у которых своё число столбцов).</summary>
    private double LevelAt(double fraction) => At(_motion.Levels, fraction);

    private double PeakAt(double fraction) => At(_motion.Peaks, fraction);

    private static double At(ReadOnlySpan<double> values, double fraction) =>
        values[Math.Clamp((int)(fraction * values.Length), 0, values.Length - 1)];

    // Плавная кривая через центры полос: заливка тает книзу, по верху — яркая кромка.
    private void RenderSpectrum(DrawingContext dc)
    {
        var levels = _motion.Levels;
        var width = ActualWidth;
        var height = ActualHeight;
        var points = new Point[levels.Length + 2];
        points[0] = new Point(0, Y(levels[0]));
        for (var i = 0; i < levels.Length; i++)
            points[i + 1] = new Point(width * (i + 0.5) / levels.Length, Y(levels[i]));
        points[^1] = new Point(width, Y(levels[^1]));

        var fill = new StreamGeometry();
        using (var ctx = fill.Open())
        {
            ctx.BeginFigure(new Point(0, height), true, true);
            ctx.LineTo(points[0], false, false);
            Curve(ctx, points);
            ctx.LineTo(new Point(width, height), false, false);
        }
        fill.Freeze();
        var edge = new StreamGeometry();
        using (var ctx = edge.Open())
        {
            ctx.BeginFigure(points[0], false, false);
            Curve(ctx, points);
        }
        edge.Freeze();
        dc.PushOpacityMask(_masks!.Falling);
        dc.DrawGeometry(_brush, null, fill);
        dc.Pop();
        dc.DrawGeometry(null, _thinPen, edge);

        double Y(double level) => height - 1 - (height - 3) * level;
    }

    // Сглаженная линия: изгибы через точки, вершины — посередине между соседями.
    private static void Curve(StreamGeometryContext ctx, Point[] points)
    {
        for (var i = 1; i < points.Length - 1; i++)
        {
            var mid = new Point((points[i].X + points[i + 1].X) / 2, (points[i].Y + points[i + 1].Y) / 2);
            ctx.QuadraticBezierTo(points[i], mid, true, true);
        }
        ctx.LineTo(points[^1], true, true);
    }

    // Волна в пикселях (WaveRaster): та же форма, толщины и прозрачности, что у векторной ниже; цвет — сплошной или по градиенту
    // слева направо. Другие кисти (градиент сверху вниз по фигуре) остаются векторными.
    private WaveRaster? _raster;
    private WriteableBitmap? _waveBitmap;
    private int[]? _waveColumns;
    private readonly double[] _waveX = new double[WaveSamples + 1];
    private readonly double[] _waveY = new double[WaveSamples + 1];

    private bool TryRasterWave(DrawingContext dc)
    {
        var width = (int)Math.Round(ActualWidth * _scale);
        var height = (int)Math.Round(ActualHeight * _scale);
        if (width < 2 || height < 2)
            return false;
        if (_waveColumns is null || _waveColumns.Length != width)
        {
            IReadOnlyList<(Rgb, double)>? stops = _spread is { } spread
                ? spread.Select(s => (new Rgb(s.Color.R, s.Color.G, s.Color.B), s.Offset)).ToList()
                : _brush is SolidColorBrush { Opacity: 1 } solid ? [(new Rgb(solid.Color.R, solid.Color.G, solid.Color.B), 0)] : null;
            if (stops is null)
                return false;
            _waveColumns = WaveRaster.Columns(stops, width);
        }
        _raster ??= new WaveRaster();
        _raster.Resize(width, height);
        if (_waveBitmap is null || _waveBitmap.PixelWidth != width || _waveBitmap.PixelHeight != height)
            _waveBitmap = new WriteableBitmap(width, height, 96 * _scale, 96 * _scale, PixelFormats.Pbgra32, null);
        _raster.Clear();
        var levels = _motion.Levels;
        var middle = ActualHeight / 2;
        var third = Math.Max(1, levels.Length / 3);
        for (var wave = 2; wave >= 0; wave--)
        {
            var from = wave * third;
            var to = wave == 2 ? levels.Length : from + third;
            var loudest = 0.0;
            for (var i = from; i < to; i++)
                loudest = Math.Max(loudest, levels[i]);
            var amplitude = (middle - 2) * loudest;
            for (var s = 0; s <= WaveSamples; s++)
            {
                var t = (double)s / WaveSamples;
                var envelope = Math.Sin(Math.PI * t);
                _waveX[s] = ActualWidth * t * _scale;
                _waveY[s] = (middle + amplitude * envelope * Math.Sin(t * Math.PI * (3 + wave * 1.6) + _phase * (1 + wave * 0.45))) * _scale;
            }
            var opacity = wave == 0 ? 1 : wave == 1 ? 0.6 : 0.35;
            if (_options.Glow)
                _raster.Stroke(_waveX, _waveY, GlowThickness * _scale, _waveColumns, GlowOpacity * opacity);
            _raster.Stroke(_waveX, _waveY, (wave == 0 ? WaveLine : WaveThinLine) * _scale, _waveColumns, opacity);
        }
        _waveBitmap.WritePixels(new Int32Rect(0, 0, width, height), _raster.Pixels, width * 4, 0);
        dc.DrawImage(_waveBitmap, new Rect(0, 0, ActualWidth, ActualHeight));
        return true;
    }

    // Толщины перьев волны (как у _pen и _thinPen).
    private const double WaveLine = 1.8;
    private const double WaveThinLine = 1.4;

    // Три волны: от низких частот (удары), средних (голос) и высоких (тарелки). Чем выше частота, тем чаще и бледнее волна.
    private void RenderWave(DrawingContext dc)
    {
        if (TryRasterWave(dc))
            return;
        var levels = _motion.Levels;
        var width = ActualWidth;
        var middle = ActualHeight / 2;
        var third = Math.Max(1, levels.Length / 3);
        for (var wave = 2; wave >= 0; wave--)
        {
            var from = wave * third;
            var to = wave == 2 ? levels.Length : from + third;
            var loudest = 0.0;
            for (var i = from; i < to; i++)
                loudest = Math.Max(loudest, levels[i]);
            var amplitude = (middle - 2) * loudest;
            var geometry = new StreamGeometry();
            using (var ctx = geometry.Open())
            {
                for (var s = 0; s <= WaveSamples; s++)
                {
                    var t = (double)s / WaveSamples;
                    // Края прижаты к середине, чтобы волна не обрывалась.
                    var envelope = Math.Sin(Math.PI * t);
                    var y = middle + amplitude * envelope * Math.Sin(t * Math.PI * (3 + wave * 1.6) + _phase * (1 + wave * 0.45));
                    var point = new Point(width * t, y);
                    if (s == 0)
                        ctx.BeginFigure(point, false, false);
                    else
                        ctx.LineTo(point, true, true);
                }
            }
            geometry.Freeze();
            DrawGlowing(dc, geometry, wave == 0 ? _pen : _thinPen, wave == 0 ? 1 : wave == 1 ? 0.6 : 0.35);
        }
    }

    /// <summary>Маски яркости по высоте (в точках блока): строятся один раз на размер.</summary>
    private sealed class Masks(double height)
    {
        // Яркие концы капсул, середина чуть темнее: столбик выглядит объёмным, а не плоской полоской.
        public Brush Center { get; } = Vertical(height, (0, 1), (0.5, 0.72), (1, 1));
        // Основание тусклее, верх ярче: так рисуют огни и столбики аппаратных анализаторов.
        public Brush Rising { get; } = Vertical(height, (0, 1), (1, 0.45));
        // Заливка спектра тает книзу.
        public Brush Falling { get; } = Vertical(height, (0, 0.75), (1, 0.06));

        private static Brush Vertical(double height, params (double Offset, double Alpha)[] stops)
        {
            var brush = new LinearGradientBrush(
                new GradientStopCollection(stops.Select(s => new GradientStop(Color.FromScRgb((float)s.Alpha, 1, 1, 1), s.Offset))),
                new Point(0, 0), new Point(0, Math.Max(1, height)))
            {
                MappingMode = BrushMappingMode.Absolute,
            };
            brush.Freeze();
            return brush;
        }
    }
}
