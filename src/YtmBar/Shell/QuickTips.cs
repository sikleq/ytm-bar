using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace YtmBar.Shell;

/// <summary>
/// Подсказки кнопок, которые меняются сразу при переходе на соседнюю кнопку. Стандартная подсказка WPF остаётся открытой, пока курсор
/// идёт в сторону от кнопки к самой подсказке, и над соседними кнопками оставалась прежней (жалоба владельца 01.11.2026). Поэтому
/// стандартная у кнопки выключается при наведении, а эта показывается сама. Подсказки недоступных кнопок остаются стандартными: такие
/// кнопки сюда не попадают, мышь их не видит.
/// </summary>
internal static class QuickTips
{
    private static readonly TimeSpan OpenDelay = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan LeavePoll = TimeSpan.FromMilliseconds(150);
    private static readonly DispatcherTimer Opener = new() { Interval = OpenDelay };
    private static readonly DispatcherTimer LeaveWatch = new() { Interval = LeavePoll };
    private static FrameworkElement? _owner;
    private static ToolTip? _tip;

    static QuickTips()
    {
        Opener.Tick += (_, _) =>
        {
            Opener.Stop();
            Open();
        };
        LeaveWatch.Tick += (_, _) =>
        {
            if (_owner is null || !CursorIsOver(_owner))
                Switch(null);
        };
    }

    public static void Attach(Window window)
    {
        window.PreviewMouseMove += (_, e) => Switch(OwnerOf(e.OriginalSource as DependencyObject));
        // Нажатие могло сменить смысл кнопки: подсказка закрывается и не возвращается, пока курсор не перейдёт на другую.
        window.PreviewMouseDown += (_, _) =>
        {
            Opener.Stop();
            CloseTip();
        };
        window.MouseLeave += (_, _) => Switch(null);
        window.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false)
                Switch(null);
        };
    }

    private static FrameworkElement? OwnerOf(DependencyObject? source)
    {
        for (var d = source; d is not null; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d))
        {
            if (d is FrameworkElement { ToolTip: not null } element)
                return element;
        }
        return null;
    }

    private static void Switch(FrameworkElement? owner)
    {
        if (ReferenceEquals(owner, _owner))
            return;
        var wasOpen = _tip is not null;
        CloseTip();
        Opener.Stop();
        _owner = owner;
        if (owner is null)
        {
            LeaveWatch.Stop();
            return;
        }
        Own(owner);
        LeaveWatch.Start();
        // Подсказка уже была открыта: у соседней кнопки сразу, без задержки.
        if (wasOpen)
            Open();
        else
            Opener.Start();
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FrameworkElement, object> Owned = new();

    /// <summary>
    /// Стандартная подсказка элемента выключена навсегда, пока он доступен: её показывает эта. Раньше она включалась обратно,
    /// как только курсор уходил, и если уход был ложным (на панели задач так бывает), над обложкой виджета всплывали две
    /// подсказки сразу (жалоба владельца 09.11.2026). Недоступной кнопке стандартная возвращается: мышь такую кнопку не видит.
    /// </summary>
    internal static void Own(FrameworkElement element)
    {
        if (Owned.TryGetValue(element, out _))
            return;
        Owned.Add(element, element);
        element.IsEnabledChanged += (_, _) => Sync(element);
        Sync(element);
    }

    private static void Sync(FrameworkElement element) => ToolTipService.SetIsEnabled(element, !element.IsEnabled);

    private static void Open()
    {
        if (_owner is not { ToolTip: { } text } owner || !owner.IsVisible)
            return;
        _tip = new ToolTip { Content = text, PlacementTarget = owner, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, IsOpen = true };
    }

    private static void CloseTip()
    {
        if (_tip is not null)
            _tip.IsOpen = false;
        _tip = null;
    }

    private static bool CursorIsOver(FrameworkElement element)
    {
        if (!Native.GetCursorPos(out var cursor) || !element.IsVisible || PresentationSource.FromVisual(element) is null)
            return false;
        var at = element.PointFromScreen(new Point(cursor.X, cursor.Y));
        return at.X >= 0 && at.Y >= 0 && at.X < element.ActualWidth && at.Y < element.ActualHeight;
    }
}
