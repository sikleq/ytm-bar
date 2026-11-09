using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Прозрачное окно поверх панели задач для значка отметки. Блок визуализатора встроен в панель и рисовать
/// за своим краем не может, поэтому улетающий значок живёт здесь. Мышь окно пропускает, фокус не берёт.
/// </summary>
public sealed class ReactionFlightWindow : Window
{
    private const double IconDip = 30;
    private const double MinWidthDip = 96;

    private static readonly IEasingFunction EaseOut = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    private static readonly IEasingFunction EaseIn = Frozen(new CubicEase { EasingMode = EasingMode.EaseIn });
    private static readonly IEasingFunction Pop = Frozen(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.8 });

    private readonly Path _icon = new() { Width = 960, Height = 960 };
    private readonly Viewbox _box = new() { Width = IconDip, Height = IconDip, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly ScaleTransform _scale = new();
    private readonly TranslateTransform _move = new();
    private readonly Canvas _canvas = new();
    private int _run;

    public ReactionFlightWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        _box.Child = new Canvas { Width = 960, Height = 960, Children = { _icon } };
        _box.RenderTransform = new TransformGroup { Children = { _scale, _move } };
        _canvas.Children.Add(_box);
        Content = _canvas;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var style = (long)Native.GetWindowLongPtr(hwnd, Native.GwlExStyle);
            Native.SetWindowLongPtr(hwnd, Native.GwlExStyle,
                (IntPtr)(style | Native.WsExToolWindow | Native.WsExTransparent | Native.WsExNoActivate));
            WindowChrome.DisableTransitions(hwnd);
        };
    }

    /// <returns>false, если окно поставить не удалось: значок тогда показывает сам блок.</returns>
    public bool Fly(IntPtr block, Geometry glyph, Brush fill, bool liked)
    {
        if (!Native.GetWindowRect(block, out var rect) || rect.Right <= rect.Left || rect.Bottom <= rect.Top)
            return false;
        var scale = Math.Max(1, Native.GetDpiForWindow(block) / 96.0);
        var blockWidth = (rect.Right - rect.Left) / scale;
        var blockHeight = (rect.Bottom - rect.Top) / scale;
        var width = Math.Max(blockWidth, MinWidthDip);
        var height = blockHeight + ReactionFlight.HeadroomDip;
        var left = (rect.Left + rect.Right) / 2 - (int)(width * scale / 2);
        var top = rect.Bottom - (int)(height * scale);

        _icon.Data = glyph;
        _icon.Fill = fill;
        Canvas.SetLeft(_box, (width - IconDip) / 2);
        Canvas.SetTop(_box, height - blockHeight / 2 - IconDip / 2);
        Width = width;
        Height = height;
        Show();
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, Native.HwndTopmost, left, top,
            (int)(width * scale), (int)(height * scale), Native.SwpShowWindow | Native.SwpNoActivate);

        var flight = ReactionFlight.For(liked);
        var run = ++_run;
        var opacity = Timeline(flight.Opacity);
        // Новая отметка во время полёта начинает полёт заново: прятать окно может только последний запуск.
        opacity.Completed += (_, _) =>
        {
            if (run == _run)
                Hide();
        };
        _box.BeginAnimation(OpacityProperty, opacity);
        var size = Timeline(flight.Scale);
        _scale.BeginAnimation(ScaleTransform.ScaleXProperty, size);
        _scale.BeginAnimation(ScaleTransform.ScaleYProperty, size);
        _move.BeginAnimation(TranslateTransform.XProperty, Timeline(flight.X));
        _move.BeginAnimation(TranslateTransform.YProperty, Timeline(flight.Y));
        return true;
    }

    private static DoubleAnimationUsingKeyFrames Timeline(IReadOnlyList<FlightFrame> frames)
    {
        var timeline = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        foreach (var frame in frames)
        {
            timeline.KeyFrames.Add(new EasingDoubleKeyFrame(
                frame.Value, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(frame.Ms)), Ease(frame.Ease)));
        }
        return timeline;
    }

    private static IEasingFunction? Ease(FlightEase ease) => ease switch
    {
        FlightEase.Out => EaseOut,
        FlightEase.In => EaseIn,
        FlightEase.Pop => Pop,
        _ => null,
    };

    private static T Frozen<T>(T easing) where T : Freezable, IEasingFunction
    {
        easing.Freeze();
        return easing;
    }
}
