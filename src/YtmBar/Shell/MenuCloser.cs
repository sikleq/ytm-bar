using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;

namespace YtmBar.Shell;

/// <summary>
/// Закрывает меню при нажатии мыши мимо него. С 04.11.2026 окна на панели задач отсоединены от очереди ввода панели
/// (<see cref="TaskbarChildWindow"/>), программа при щелчке по ним не становится активной, и меню WPF больше не узнавало
/// о щелчке в другом месте: висело, пока не выберешь пункт (жалоба владельца 09.11.2026). Поэтому, пока меню открыто,
/// кнопки мыши проверяются сами.
/// </summary>
internal static class MenuCloser
{
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(30);

    public static void Attach(ContextMenu menu)
    {
        var wasDown = AnyButtonDown();
        var timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = Poll };
        timer.Tick += (_, _) =>
        {
            if (!menu.IsOpen)
            {
                timer.Stop();
                return;
            }
            var isDown = AnyButtonDown();
            if (IsOutsideClick(wasDown, isDown, CursorOverMenu()))
                menu.IsOpen = false;
            wasDown = isDown;
        };
        menu.Closed += (_, _) => timer.Stop();
        timer.Start();
    }

    /// <summary>Закрыть, когда кнопку только что нажали (а не держат с момента открытия) и курсор не над меню.</summary>
    internal static bool IsOutsideClick(bool wasDown, bool isDown, bool overMenu) => isDown && !wasDown && !overMenu;

    private static bool AnyButtonDown() =>
        IsDown(Native.VkLButton) || IsDown(Native.VkRButton) || IsDown(Native.VkMButton);

    private static bool IsDown(int key) => (Native.GetAsyncKeyState(key) & 0x8000) != 0;

    // Меню, его подменю и образец стиля рядом — всплывающие окна WPF этой программы (PopupRoot).
    private static bool CursorOverMenu()
    {
        if (!Native.GetCursorPos(out var point))
            return true;
        var root = Native.GetAncestor(Native.WindowFromPoint(point), Native.GaRoot);
        return root != IntPtr.Zero && HwndSource.FromHwnd(root)?.RootVisual?.GetType().Name == "PopupRoot";
    }
}
