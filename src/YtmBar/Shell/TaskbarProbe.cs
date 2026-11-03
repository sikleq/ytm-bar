using System.Runtime.InteropServices;
using System.Windows.Automation;
using YtmBar.Core;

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

    // Все свойства приходят одним ответом, без живых ссылок на элементы. Без этого каждый обход панели оставлял
    // 20 КБ в программе и 40–50 КБ в Проводнике, которые не отдавала даже сборка мусора: за ночь программа выросла
    // с 200 МБ до 1 ГБ, а Проводник до 1,7 ГБ (замер 02.11.2026). С кэшем рост почти пропал, и обход быстрее на треть.
    private static readonly CacheRequest Properties = CreateProperties();

    // Объект панели один на её окно. FromHandle на каждый обход оставлял ещё 2,4 КБ, которые не отдавала сборка мусора:
    // 12 МБ на 5200 обходов против 1–2 МБ с одним объектом (пробник 02.11.2026). Обходы идут по одному, см. TaskbarHost.
    private static readonly SameKeyCache<IntPtr, AutomationElement> Roots = new();

    private static CacheRequest CreateProperties()
    {
        var request = new CacheRequest { AutomationElementMode = AutomationElementMode.None, TreeScope = TreeScope.Element };
        request.Add(AutomationElement.BoundingRectangleProperty);
        request.Add(AutomationElement.ProcessIdProperty);
        request.Add(AutomationElement.AutomationIdProperty);
        request.Add(AutomationElement.ClassNameProperty);
        request.Add(TogglePattern.Pattern);
        request.Add(TogglePattern.ToggleStateProperty);
        return request;
    }

    private static bool Locate(out IntPtr taskbar, out Native.Rect bounds, out int trayLeft)
    {
        trayLeft = 0;
        bounds = default;
        taskbar = Native.FindWindow(TaskbarClass, null);
        if (taskbar == IntPtr.Zero || !Native.GetWindowRect(taskbar, out bounds))
            return false;
        var tray = Native.FindWindowEx(taskbar, IntPtr.Zero, TrayClass, null);
        trayLeft = tray != IntPtr.Zero && Native.GetWindowRect(tray, out var trayRect) ? trayRect.Left : bounds.Right;
        return true;
    }

    /// <summary>Проверка раз в секунду: только вызовы Win32 без UI Automation, обход панели (<see cref="Take"/>) идёт лишь при изменении.</summary>
    public static TaskbarShape? ReadShape()
    {
        if (!Locate(out var taskbar, out var bounds, out var trayLeft))
            return null;
        long windows = 0;
        Native.EnumWindows((hwnd, _) =>
        {
            var exStyle = (long)Native.GetWindowLongPtr(hwnd, Native.GwlExStyle);
            if (TaskbarWindows.HasButton(Native.IsWindowVisible(hwnd), exStyle, Native.GetWindow(hwnd, Native.GwOwner) != IntPtr.Zero))
                windows = unchecked(windows + TaskbarWindows.Term(hwnd, Native.IsCloaked(hwnd)));
            return true;
        }, IntPtr.Zero);
        return new TaskbarShape(taskbar, bounds.Left, bounds.Top, bounds.Right, bounds.Bottom, trayLeft, Native.GetDpiForWindow(taskbar), windows);
    }

    /// <summary>Работает с explorer.exe через UIA: вызывать не из потока интерфейса.</summary>
    public static TaskbarSnapshot? Take(int ownProcessId)
    {
        if (!Locate(out var taskbar, out var bounds, out var trayLeft))
            return null;

        var occupied = new List<Span> { new(trayLeft, bounds.Right) };
        var flyoutOpen = false;
        var startFound = false;
        var root = Roots.Get(taskbar, AutomationElement.FromHandle);
        try
        {
            using (Properties.Activate())
            {
                foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                {
                    if (ReadSpan(element, ownProcessId, bounds) is { } span)
                        occupied.Add(TaskbarLayout.ClipToTray(span, trayLeft));
                    flyoutOpen |= IsToggledOn(element);
                    startFound |= IsStartButton(element);
                }
            }
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or COMException or InvalidOperationException)
        {
            Roots.Reset();
            throw;
        }

        // Запись 30.10.2026: в момент открытия «Пуска» Windows на долю секунды отдаёт пустую панель (только трей,
        // даже без кнопки «Пуск»). По такому снимку виджет «видел» свободную панель и уезжал к трею.
        var incomplete = !startFound;
        // Устаревший объект панели не должен навсегда оставить снимок неполным: следующий обход возьмёт новый.
        if (incomplete)
            Roots.Reset();
        return new TaskbarSnapshot(taskbar, bounds, trayLeft, occupied, Native.GetDpiForWindow(taskbar), flyoutOpen || incomplete);
    }

    private static bool IsStartButton(AutomationElement element)
    {
        try
        {
            return element.Cached.AutomationId == "StartButton";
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
            return element.Cached.ClassName == "ToggleButton"
                && element.GetCachedPropertyValue(TogglePattern.ToggleStateProperty) is ToggleState.On;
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
            var info = element.Cached;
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
