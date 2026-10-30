using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Прозрачное окно, встроенное в панель задач (идея FluentFlyout): становится дочерним окном
/// Shell_TrayWnd, поэтому прячется вместе с панелью в полноэкранных играх и видео.
/// </summary>
public class TaskbarChildWindow : Window
{
    // Окно создаётся за пределами панели, чтобы до первой расстановки не мелькнуть поверх значков.
    private const double OffscreenDip = -32000;

    private IntPtr _parent;

    public TaskbarChildWindow()
    {
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Focusable = false;
        Left = OffscreenDip;
        Top = OffscreenDip;
    }

    public IntPtr Hwnd { get; private set; }

    /// <summary>Где окно стоит сейчас, в экранных пикселях; null, если скрыто.</summary>
    public Span? ScreenSpan { get; private set; }

    public void EnsureCreated() => Hwnd = new WindowInteropHelper(this).EnsureHandle();

    /// <returns>false, если встроить не удалось (причина в журнале).</returns>
    public bool EnsureParent(IntPtr taskbar)
    {
        if (taskbar == _parent && Native.IsWindow(_parent))
            return true;
        var style = (long)Native.GetWindowLongPtr(Hwnd, Native.GwlStyle);
        style = (style & ~Native.WsPopup) | Native.WsChild;
        Native.SetWindowLongPtr(Hwnd, Native.GwlStyle, (IntPtr)style);
        if (Native.SetParent(Hwnd, taskbar) == IntPtr.Zero && Marshal.GetLastPInvokeError() != 0)
        {
            Log.Warn($"{Title}: SetParent не сработал, код {Marshal.GetLastPInvokeError()}");
            return false;
        }
        _parent = taskbar;
        ScreenSpan = null;
        Log.Info($"{Title}: встроено в панель задач");
        return true;
    }

    internal void PlaceAt(TaskbarSnapshot snapshot, Span slot)
    {
        var point = new Native.Point { X = slot.Left, Y = snapshot.Bounds.Top };
        Native.ScreenToClient(_parent, ref point);
        if (!IsVisible)
        {
            // Сначала ставим окно на место скрытым, потом показываем: иначе WPF покажет его
            // в старой точке, и оно на миг ляжет поверх закреплённых значков.
            Native.SetWindowPos(Hwnd, Native.HwndTop, point.X, point.Y, slot.Width, snapshot.Height, Native.SwpNoActivate);
            Show();
        }
        // HWND_TOP: иначе слой XAML самой панели закрывает окно.
        Native.SetWindowPos(Hwnd, Native.HwndTop, point.X, point.Y, slot.Width, snapshot.Height,
            Native.SwpNoActivate | Native.SwpShowWindow);
        ScreenSpan = slot;
    }

    public void HideChild()
    {
        if (IsVisible)
            Hide();
        ScreenSpan = null;
    }
}
