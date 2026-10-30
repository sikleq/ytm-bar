using System.Windows.Automation;

namespace YtmBar.Shell;

/// <summary>Снимок панели задач: её размер, трей и занятые кнопками места (через UI Automation).</summary>
/// <param name="ShellFlyoutOpen">
/// Открыт «Пуск», поиск, виджеты или представление задач. Пока они открыты, Windows отдаёт кнопки панели
/// с неверными местами, и раскладку по такому снимку делать нельзя.
/// </param>
internal sealed record TaskbarSnapshot(IntPtr Handle, Native.Rect Bounds, int TrayLeft, IReadOnlyList<Span> Occupied, uint Dpi,
    bool ShellFlyoutOpen = false)
{
    public int Height => Bounds.Bottom - Bounds.Top;
    public double Scale => Dpi > 0 ? Dpi / 96.0 : 1.0;
}

internal static class TaskbarProbe
{
    private const string TaskbarClass = "Shell_TrayWnd";
    private const string TrayClass = "TrayNotifyWnd";

    /// <summary>Работает с explorer.exe через UIA: вызывать не из потока интерфейса.</summary>
    public static TaskbarSnapshot? Take(int ownProcessId)
    {
        var taskbar = Native.FindWindow(TaskbarClass, null);
        if (taskbar == IntPtr.Zero || !Native.GetWindowRect(taskbar, out var bounds))
            return null;

        var tray = Native.FindWindowEx(taskbar, IntPtr.Zero, TrayClass, null);
        var trayLeft = tray != IntPtr.Zero && Native.GetWindowRect(tray, out var trayRect) ? trayRect.Left : bounds.Right;

        var occupied = new List<Span> { new(trayLeft, bounds.Right) };
        var frameWidth = bounds.Right - bounds.Left;
        var frameHeight = bounds.Bottom - bounds.Top;
        var flyoutOpen = false;
        foreach (AutomationElement element in AutomationElement.FromHandle(taskbar)
                     .FindAll(TreeScope.Descendants, Condition.TrueCondition))
        {
            if (ReadSpan(element, ownProcessId, frameWidth, frameHeight) is { } span)
                occupied.Add(span);
            flyoutOpen |= IsToggledOn(element);
        }

        return new TaskbarSnapshot(taskbar, bounds, trayLeft, occupied, Native.GetDpiForWindow(taskbar), flyoutOpen);
    }

    // «Пуск», поиск, виджеты, представление задач — кнопки-переключатели; On, пока открыто их окно.
    private static bool IsToggledOn(AutomationElement element)
    {
        try
        {
            return element.Current.ClassName == "ToggleButton"
                && element.TryGetCurrentPattern(TogglePattern.Pattern, out var pattern)
                && ((TogglePattern)pattern).Current.ToggleState == ToggleState.On;
        }
        catch (ElementNotAvailableException)
        {
            return false;
        }
    }

    private static Span? ReadSpan(AutomationElement element, int ownProcessId, int frameWidth, int frameHeight)
    {
        try
        {
            var info = element.Current;
            var r = info.BoundingRectangle;
            // Наше же окно виджета и большие контейнеры (сама панель) не считаем.
            if (info.ProcessId == ownProcessId || r.IsEmpty || r.Width <= 0 || r.Width > frameWidth / 2.0
                || r.Height < frameHeight / 2.0)
                return null;
            return new Span((int)r.Left, (int)r.Right);
        }
        catch (ElementNotAvailableException)
        {
            return null; // кнопка исчезла, пока мы обходили панель: её место уже свободно
        }
    }
}
