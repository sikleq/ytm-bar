using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Лава за стеклом окна программы — та же лампа, что под стеклом виджета (просьба владельца 12.11.2026): те же цвета,
/// скорость и «движется, пока играет музыка». Кадр маленький (144×80), страница растягивает его с размытием под панелями
/// сайта. Считается, только пока окно на виду: в трее, в мини-экране и свёрнутым — ни одного кадра.
/// </summary>
internal sealed class PageLava
{
    private const double LampWidth = 72;
    private const double PerBlob = 18;
    private const int PixelWidth = 144;
    private const int PixelHeight = 80;
    private static readonly TimeSpan FrameTime = TimeSpan.FromMilliseconds(83);
    private static readonly TimeSpan IdleCheck = TimeSpan.FromSeconds(1);

    private readonly LavaSim _sim = new(LampWidth, seed: 7, perBlob: PerBlob);
    private readonly int[] _pixels = new int[PixelWidth * PixelHeight];
    private readonly DispatcherTimer _timer = new();
    private readonly Func<bool> _visible;
    private readonly Func<AppSettings> _settings;
    private readonly Func<PlayerState> _state;
    private readonly Func<IReadOnlyList<Rgb>> _cover;
    private readonly Action<string> _post;
    private DateTime _last = DateTime.UtcNow;
    private LavaColors? _sentColors;
    private bool _sentOnce;

    /// <param name="post">Отдать кадр странице (data:image/png;base64,…).</param>
    public PageLava(Func<bool> visible, Func<AppSettings> settings, Func<PlayerState> state, Func<IReadOnlyList<Rgb>> cover, Action<string> post)
    {
        _visible = visible;
        _settings = settings;
        _state = state;
        _cover = cover;
        _post = post;
        _sim.Step(20);
        _timer.Interval = IdleCheck;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    /// <summary>Лава нужна в окне: стеклянная тема, стекло в окне, лава в окне и под стеклом она видна.</summary>
    public static bool Wanted(AppSettings s) => s is { GlassWidgets: true, GlassPage: true, PageLava: true } && Tuning.Tint(s, glass: true) >= 0.5;

    /// <summary>Настройки поменялись: следующий кадр рисуется сразу, даже на паузе.</summary>
    public void Invalidate() => _sentOnce = false;

    private void Tick()
    {
        var settings = _settings();
        var now = DateTime.UtcNow;
        var elapsed = Math.Min(0.25, (now - _last).TotalSeconds);
        _last = now;
        if (!Wanted(settings) || !_visible())
        {
            _timer.Interval = IdleCheck;
            _sentOnce = false;
            return;
        }
        _timer.Interval = FrameTime;
        var moves = settings.GlassMotion && _state().Playing;
        var colors = LavaPalettes.For(settings, _cover());
        if (moves)
            _sim.Step(elapsed * LavaPalettes.Speed(settings));
        else if (_sentOnce && colors == _sentColors)
            return;
        _sim.Render(_pixels, PixelWidth, PixelHeight, colors);
        _post(Encode(_pixels));
        _sentColors = colors;
        _sentOnce = true;
    }

    private static string Encode(int[] pixels)
    {
        var bitmap = BitmapSource.Create(PixelWidth, PixelHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, PixelWidth * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return "data:image/png;base64," + Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
    }
}
