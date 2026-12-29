using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>Окна над панелью растут вверх: нижний край остаётся на месте, когда меняется высота (фильтры микса, строки истории).</summary>
internal static class WindowBottom
{
    public static PixelRect WorkAreaOf(PixelRect window)
    {
        var area = System.Windows.Forms.Screen.FromRectangle(
            new System.Drawing.Rectangle(window.Left, window.Top, window.Width, window.Height)).WorkingArea;
        return new PixelRect(area.Left, area.Top, area.Width, area.Height);
    }

    public static void Keep(Window window, double previousHeightDip, double newHeightDip)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (!Native.GetWindowRect(hwnd, out var r))
            return;
        var scale = VisualTreeHelper.GetDpi(window).DpiScaleY;
        // Высоту берём из раскладки: само окно в этот момент ещё старого размера.
        var now = new PixelRect(r.Left, r.Top, r.Right - r.Left, (int)Math.Round(newHeightDip * scale));
        var moved = MiniPlacement.KeepBottom(now, (int)Math.Round(previousHeightDip * scale));
        moved = MiniPlacement.InsideArea(moved, WorkAreaOf(moved));
        Native.SetWindowPos(hwnd, Native.HwndTopmost, moved.Left, moved.Top, moved.Width, moved.Height, Native.SwpShowWindow);
    }
}
