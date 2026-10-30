using System.Windows.Automation;

namespace YtmBar.Shell;

/// <summary>Снимок панели задач: её размер, трей и занятые кнопками места (через UI Automation).</summary>
/// <param name="ShellFlyoutOpen">
/// Снимку нельзя верить: открыт «Пуск», поиск, виджеты или представление задач, или панель отдала неполный
/// список кнопок (нет даже кнопки «Пуск»). Раскладку по такому снимку не делаем.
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
        var flyoutOpen = false;
        var startFound = false;
        foreach (AutomationElement element in AutomationElement.FromHandle(taskbar)
                     .FindAll(TreeScope.Descendants, Condition.TrueCondition))
        {
            if (ReadSpan(element, ownProcessId, bounds) is { } span)
                occupied.Add(TaskbarLayout.ClipToTray(span, trayLeft));
            flyoutOpen |= IsToggledOn(element);
            startFound |= IsStartButton(element);
        }

        // Запись 30.10.2026: в момент открытия «Пуска» Windows на долю секунды отдаёт пустую панель (только трей,
        // даже без кнопки «Пуск»). По такому снимку виджет «видел» свободную панель и уезжал к трею.
        var incomplete = !startFound;
        return new TaskbarSnapshot(taskbar, bounds, trayLeft, occupied, Native.GetDpiForWindow(taskbar), flyoutOpen || incomplete);
    }

    private static bool IsStartButton(AutomationElement element)
    {
        try
        {
            return element.Current.AutomationId == "StartButton";
        }
        catch (ElementNotAvailableException)
        {
            return false;
        }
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

    private static Span? ReadSpan(AutomationElement element, int ownProcessId, Native.Rect bar)
    {
        try
        {
            var info = element.Current;
            var r = info.BoundingRectangle;
            // Наше же окно виджета, большие контейнеры (сама панель) и всплывающее над панелью (подсказки значков трея,
            // окно скрытых значков) не считаем: иначе место у трея «занято», пока мышь у даты, и полоски уезжают.
            if (info.ProcessId == ownProcessId || r.IsEmpty || r.Width <= 0 || r.Width > (bar.Right - bar.Left) / 2.0
                || !TaskbarLayout.SitsOnBar(r.Top, r.Bottom, bar.Top, bar.Bottom))
                return null;
            return new Span((int)r.Left, (int)r.Right);
        }
        catch (ElementNotAvailableException)
        {
            return null; // кнопка исчезла, пока мы обходили панель: её место уже свободно
        }
    }
}
