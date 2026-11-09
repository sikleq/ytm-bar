using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace YtmBar.Shell;

/// <summary>Уход окна за край экрана (трей), см. <c>MainWindow.Park</c>.</summary>
internal static class WindowParking
{
    /// <summary>
    /// Снять «развёрнуто» со спрятанного окна и поставить его обычного размера в точку <paramref name="offscreenDip"/>.
    /// У спрятанного окна WPF меняет WindowState только у себя: для Windows оно оставалось развёрнутым, при показе за краем
    /// снова растягивалось на экран, и программа закрывалась лишь со второго раза (жалоба владельца 09.11.2026).
    /// </summary>
    public static void DropMaximized(Window window, double offscreenDip)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero)
            return;
        var style = (long)Native.GetWindowLongPtr(hwnd, Native.GwlStyle);
        Native.SetWindowLongPtr(hwnd, Native.GwlStyle, (IntPtr)(style & ~Native.WsMaximize));
        var dpi = VisualTreeHelper.GetDpi(window);
        var normal = window.RestoreBounds;
        Native.SetWindowPos(hwnd, IntPtr.Zero, (int)offscreenDip, (int)offscreenDip,
            (int)Math.Round(normal.Width * dpi.DpiScaleX), (int)Math.Round(normal.Height * dpi.DpiScaleY),
            Native.SwpNoZOrder | Native.SwpNoActivate | Native.SwpFrameChanged);
    }
}
