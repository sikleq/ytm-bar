using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using YtmBar.Core;
using YtmBar.Shell;

namespace YtmBar;

/// <summary>
/// Мини-экран клипа: то же окно без рамки, поверх всех окон, не в Alt+Tab.
/// Перетаскивается за видео (CSS app-region), растягивается за углы тонкой рамки с сохранением 16:9.
/// </summary>
public partial class MainWindow
{
    private static readonly IntPtr HwndTopmost = new(-1);
    private static readonly IntPtr HwndNoTopmost = new(-2);
    private const double NormalMinWidth = 720;
    private const double NormalMinHeight = 480;
    // Рамка вокруг видео, за которую тянут: её пиксели принадлежат окну, а не WebView2.
    private const double ResizeBorderDip = 6;

    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x00000080;
    private const long WsExAppWindow = 0x00040000;
    private const int WmNcLButtonDblClk = 0x00A3;
    private const int WmSizing = 0x0214;
    private const int WmExitSizeMove = 0x0232;
    private const int WmszLeft = 1, WmszTop = 3, WmszTopLeft = 4, WmszTopRight = 5, WmszBottomLeft = 7;

    private MiniRestore? _mini;

    // Как было до мини-экрана, чтобы вернуть размер окна и показать его, если оно было открыто.
    private sealed record MiniRestore(WindowState State, Rect Bounds, bool WasVisible);

    /// <summary>Мини-экран перетащили или растянули (пиксели экрана).</summary>
    public event EventHandler<PixelRect>? MiniMoved;

    /// <summary>Пользователь закрыл мини-экран крестиком окна или Alt+F4.</summary>
    public event EventHandler? MiniCloseRequested;

    public bool IsMini => _mini is not null;

    private int BorderPx => (int)Math.Round(ResizeBorderDip * DpiScale);

    private double DpiScale => PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;

    /// <summary>Показать мини-экран в заданном прямоугольнике (пиксели экрана).</summary>
    internal void EnterMini(PixelRect screen, bool onTop)
    {
        // Окно из трея не возвращается на своё место: иначе оно на миг появилось бы на экране во весь размер.
        if (TakeParkedPlace() is { } parked)
        {
            _mini ??= new MiniRestore(parked.State, new Rect(parked.Left, parked.Top, Width, Height), WasVisible: false);
            ShowActivated = true;
        }
        _mini ??= new MiniRestore(WindowState, RestoreBounds.IsEmpty ? new Rect(Left, Top, Width, Height) : RestoreBounds, IsVisible);
        // Минимальный размер обычного окна (720×480) иначе растянул бы мини-экран и вытолкнул его за край экрана.
        MinWidth = 0;
        MinHeight = 0;
        WindowState = WindowState.Normal;
        WindowStyle = WindowStyle.None;
        // Растягивание требует изменяемой рамки; WindowChrome убирает её видимую часть и сам отвечает
        // «здесь тянуть» на кольце шириной ResizeBorderDip, которое не закрыто WebView2.
        ResizeMode = ResizeMode.CanResize;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome
        {
            CaptionHeight = 0,
            ResizeBorderThickness = new Thickness(ResizeBorderDip),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        });
        ShowInTaskbar = false;
        Topmost = onTop;
        Web.Margin = new Thickness(ResizeBorderDip);
        if (!IsVisible)
            Show();
        var hwnd = new WindowInteropHelper(this).Handle;
        SetToolWindow(hwnd, on: true);
        WindowChrome.ApplyMiniFrame(this, on: true);
        // Положение в пикселях экрана напрямую, чтобы не пересчитывать масштаб монитора.
        Native.SetWindowPos(hwnd, onTop ? HwndTopmost : HwndNoTopmost, screen.Left, screen.Top, screen.Width, screen.Height,
            Native.SwpShowWindow);
    }

    /// <summary>Переставить уже открытый мини-экран (кнопка «вернуть на место»).</summary>
    internal void MoveMini(PixelRect screen)
    {
        if (_mini is null)
            return;
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, Topmost ? HwndTopmost : HwndNoTopmost, screen.Left, screen.Top,
            screen.Width, screen.Height, Native.SwpShowWindow | Native.SwpNoActivate);
    }

    /// <summary>Кнопка мини-экрана «Поверх экрана».</summary>
    internal void SetMiniOnTop(bool onTop)
    {
        if (_mini is not null)
            Topmost = onTop;
    }

    /// <summary>Убрать мини-экран. Главное окно возвращается, только если было открыто: иначе приложение остаётся в трее.</summary>
    public void ExitMini()
    {
        if (_mini is not { } restore)
            return;
        _mini = null;
        Hide();
        SetToolWindow(new WindowInteropHelper(this).Handle, on: false);
        WindowChrome.ApplyMiniFrame(this, on: false);
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, null);
        Web.Margin = new Thickness(0);
        Topmost = false;
        WindowStyle = WindowStyle.SingleBorderWindow;
        ResizeMode = ResizeMode.CanResize;
        ShowInTaskbar = true;
        MinWidth = NormalMinWidth;
        MinHeight = NormalMinHeight;
        Left = restore.Bounds.Left;
        Top = restore.Bounds.Top;
        Width = restore.Bounds.Width;
        Height = restore.Bounds.Height;
        WindowState = restore.State;
        if (restore.WasVisible)
            Show();
        else
            Park();
    }

    // Окно-инструмент не попадает в Alt+Tab и на панель задач.
    private static void SetToolWindow(IntPtr hwnd, bool on)
    {
        var style = (long)Native.GetWindowLongPtr(hwnd, GwlExStyle);
        style = on ? (style | WsExToolWindow) & ~WsExAppWindow : style & ~WsExToolWindow;
        Native.SetWindowLongPtr(hwnd, GwlExStyle, (IntPtr)style);
    }

    private IntPtr MiniWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_mini is null)
            return IntPtr.Zero;
        switch (msg)
        {
            // Видео — «заголовок» окна; двойной клик по заголовку развернул бы мини-экран на весь экран.
            case WmNcLButtonDblClk:
                handled = true;
                break;
            case WmSizing:
                KeepAspect(wParam.ToInt32(), lParam);
                handled = true;
                return 1;
            case WmExitSizeMove when Native.GetWindowRect(hwnd, out var r):
                MiniMoved?.Invoke(this, new PixelRect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top));
                break;
        }
        return IntPtr.Zero;
    }

    // Во время растягивания: видео остаётся 16:9, противоположный угол на месте.
    private void KeepAspect(int edge, IntPtr lParam)
    {
        var rect = Marshal.PtrToStructure<Native.Rect>(lParam);
        var proposed = new PixelRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
        var draggingLeft = edge is WmszLeft or WmszTopLeft or WmszBottomLeft;
        var draggingTop = edge is WmszTop or WmszTopLeft or WmszTopRight;
        var fixedRect = MiniPlacement.KeepAspect(proposed, draggingLeft, draggingTop, BorderPx);
        Marshal.StructureToPtr(new Native.Rect
        {
            Left = fixedRect.Left,
            Top = fixedRect.Top,
            Right = fixedRect.Right,
            Bottom = fixedRect.Bottom,
        }, lParam, false);
    }
}
