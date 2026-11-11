using System.Diagnostics;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Живая картинка лавовой лампы: лампа (<see cref="LavaSim"/>), картинка, в которую она рисуется, и таймер кадров.
/// Кадры идут, только пока <see cref="Running"/>, и пока новые цвета перетекают из прежних; иначе картинка стоит и ничего не считает.
/// </summary>
public sealed class LavaSurface
{
    // Лава медленная, а окна на панели перерисовываются целиком при каждом кадре.
    // 24 кадра в секунду: при 12 капли двигались рывками (владелец 11.11.2026). Треть ядра при 20 кадрах тратила не лава, а
    // визуализатор над ней: 60 перерисовок в секунду вместе с лавой; теперь под визуализатором стекло без лавы.
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(42);
    // Цвет новой песни перетекает из прежнего: смена одним кадром выглядела морганием (01.11.2026).
    private const double FadeSeconds = 0.45;
    // Перед первым показом лампа уже поработала: иначе все капли лежали бы на дне.
    private const double WarmUpSeconds = 40;

    [ThreadStatic]
    private static LavaSurface? _widget;

    private readonly LavaSim _sim;
    private readonly int[] _pixels;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = new();
    private LavaColors _from;
    private LavaColors _to;
    private double _fade = 1;
    private bool _running;
    private bool _drawn;
    private bool _frozenLogged;

    /// <param name="widthDip">Ширина лампы при высоте 40 dip.</param>
    /// <param name="density">Пикселей картинки на dip: 2 даёт гладкий край и в увеличенном рисунке настроек.</param>
    public LavaSurface(double widthDip, double density = 2, int seed = 11)
    {
        _sim = new LavaSim(widthDip, seed);
        _sim.Step(WarmUpSeconds);
        var width = Math.Max(1, (int)Math.Round(widthDip * density));
        var height = Math.Max(1, (int)Math.Round(LavaSim.Height * density));
        _pixels = new int[width * height];
        Bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Pbgra32, null);
        _from = _to = LavaPalettes.FromCover([]);
        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = Frame };
        _timer.Tick += (_, _) =>
        {
            if (!Followed || !_running)
                Tick();
        };
    }

    /// <summary>Лампа стеклянных блоков виджета, плеера и визуализатора: одна на поток окон, чтобы вид, созданный заново, продолжал её.</summary>
    public static LavaSurface Widget => _widget ??= new LavaSurface(200, WidgetDensity);

    /// <summary>Пропорции общей лампы блоков: 200×40.</summary>
    public const double WidgetAspect = 5;

    // 1,5 пикселя на dip: на панели край так же гладкий, а считать и перерисовывать почти вдвое меньше, чем при 2.
    private const double WidgetDensity = 1.5;

    public WriteableBitmap Bitmap { get; }

    public double Speed { get; set; } = 1;

    /// <summary>Бас 0..1 на этом кадре: капли подпрыгивают в такт. null — лава от музыки не зависит (виджет).</summary>
    public Func<double>? Beat { get; set; }

    /// <summary>Цвета, к которым лампа идёт: лава под визуализатором берёт их у лампы виджета.</summary>
    public LavaColors Colors => _to;

    /// <summary>
    /// Прозрачность и скругление углов прямо в пикселях картинки (в пикселях картинки). Слой с прозрачностью или скруглённой обрезкой
    /// окно на панели собирало отдельно на каждой перерисовке полосок: поток отрисовки тратил 6% ядра (11.11.2026).
    /// </summary>
    public void Shape(double alpha, double cornerPixels)
    {
        alpha = Math.Clamp(alpha, 0, 1);
        if (_mask is not null && Math.Abs(alpha - _maskAlpha) < 1e-6 && Math.Abs(cornerPixels - _maskCorner) < 1e-6)
            return;
        _maskAlpha = alpha;
        _maskCorner = cornerPixels;
        _mask = LavaMask.Build(Bitmap.PixelWidth, Bitmap.PixelHeight, alpha, cornerPixels);
        Draw();
    }

    private float[]? _mask;
    private double _maskAlpha = 1;
    private double _maskCorner;

    /// <summary>Картинка для элемента Image: через связь, чтобы её никто не заморозил (см. <see cref="CreateBrush"/>).</summary>
    public void Show(System.Windows.Controls.Image image) =>
        BindingOperations.SetBinding(image, System.Windows.Controls.Image.SourceProperty, new Binding { Source = Bitmap, Mode = BindingMode.OneTime });

    /// <summary>Лава движется (стекло с движением, играет музыка). Выключили — последний кадр остаётся.</summary>
    public bool Running
    {
        get => _running;
        set
        {
            _running = value;
            Wake();
        }
    }

    /// <summary>Новые цвета: перетекают из нынешних, если лампу уже показывали.</summary>
    public void SetColors(LavaColors colors)
    {
        if (colors == _to)
        {
            Draw();
            return;
        }
        _from = Current;
        _to = colors;
        _fade = _drawn ? 0 : 1;
        Wake();
        if (!_drawn)
            Draw();
    }

    /// <summary>
    /// Кисть с лампой. Пропорции блока другие: картинка заполняет блок целиком, лишнее по краям обрезается.
    /// Картинка подключена связью, а не значением: кисть со связью заморозить нельзя. Иначе программа замораживала кисть блока
    /// вместе с картинкой, и следующий кадр падал (11.11.2026, через 2 с после запуска).
    /// </summary>
    /// <param name="aspect">Пропорции блока (ширина к высоте): кисть берёт из картинки кусок той же формы, по центру и от дна.</param>
    public ImageBrush CreateBrush(double opacity, double aspect)
    {
        var image = (double)Bitmap.PixelWidth / Bitmap.PixelHeight;
        var view = aspect < image
            ? new Rect((1 - aspect / image) / 2, 0, aspect / image, 1)
            : new Rect(0, 1 - image / aspect, 1, image / aspect);
        var brush = new ImageBrush
        {
            Stretch = Stretch.Fill,
            Viewbox = view,
            ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
            Opacity = opacity,
        };
        BindingOperations.SetBinding(brush, ImageBrush.ImageSourceProperty, new Binding { Source = Bitmap, Mode = BindingMode.OneTime });
        return brush;
    }

    private LavaColors Current => LavaColors.Mix(_from, _to, _fade);

    private void Wake()
    {
        if ((_running || _fade < 1) && !_timer.IsEnabled)
        {
            _clock.Restart();
            _timer.Start();
        }
        else if (!_running && _fade >= 1)
        {
            _timer.Stop();
        }
    }

    /// <summary>
    /// Кадры лавы идут от чужого таймера (<see cref="Advance"/>), пока он присылает их: лава под полосками рисуется в тех же
    /// кадрах, что и полоски. Своими 24 кадрами между кадрами полосок окно перерисовывалось до 84 раз в секунду вместо 60.
    /// Чужой таймер замолчал (полоски скрыты, свёрнуты) — лава сама переходит на свой.
    /// </summary>
    public bool Follows { get; set; }

    // Чужой кадр: каждый второй из 60, то есть 30 в секунду, ровно в кадр полосок.
    private static readonly TimeSpan FollowFrame = TimeSpan.FromMilliseconds(30);
    // Сколько ждать чужого кадра, прежде чем снова рисовать самой.
    private static readonly TimeSpan FollowTimeout = TimeSpan.FromMilliseconds(120);
    private readonly Stopwatch _sinceAdvance = new();

    /// <summary>Чужой кадр (см. <see cref="Follows"/>): лава рисует свой, если с прошлого прошло достаточно времени.</summary>
    public void Advance()
    {
        if (!Follows || !_running)
            return;
        _sinceAdvance.Restart();
        if (_clock.Elapsed >= FollowFrame)
            Tick();
    }

    private bool Followed => Follows && _sinceAdvance.IsRunning && _sinceAdvance.Elapsed < FollowTimeout;

    private void Tick()
    {
        var seconds = Math.Min(0.25, _clock.Elapsed.TotalSeconds);
        _clock.Restart();
        if (_running)
            _sim.Step(seconds * Speed, Beat?.Invoke() ?? 0);
        if (_fade < 1)
            _fade = Math.Min(1, _fade + seconds / FadeSeconds);
        Draw();
        if (!_running && _fade >= 1)
            _timer.Stop();
    }

    private void Draw()
    {
        if (Bitmap.IsFrozen)
        {
            // Картинку заморозили в обход кисти: лава встаёт на месте, программа продолжает работать.
            if (!_frozenLogged)
                Log.Error("Лава: картинку заморозили, кадры остановлены", new InvalidOperationException("WriteableBitmap.IsFrozen"));
            _frozenLogged = true;
            _running = false;
            _fade = 1;
            _timer.Stop();
            return;
        }
        PerfProbe.LavaFrames++;
        _sim.Render(_pixels, Bitmap.PixelWidth, Bitmap.PixelHeight, Current);
        if (_mask is { } mask)
            LavaMask.Apply(_pixels, mask);
        Bitmap.WritePixels(new Int32Rect(0, 0, Bitmap.PixelWidth, Bitmap.PixelHeight), _pixels, Bitmap.PixelWidth * 4, 0);
        _drawn = true;
    }
}
