using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace YtmBar.Shell;

/// <summary>Подсказка-образец: задержали курсор на пункте, рядом появился его живой вид. Показана всегда одна.</summary>
internal static class HoverPreview
{
    private static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(350);
    private static readonly DispatcherTimer Timer = new() { Interval = Delay };
    private static Popup? _open;
    private static Action? _pending;

    static HoverPreview() => Timer.Tick += (_, _) =>
    {
        Timer.Stop();
        _pending?.Invoke();
    };

    public static void Attach(FrameworkElement target, Func<FrameworkElement?> create, PlacementMode placement)
    {
        target.MouseEnter += (_, _) =>
        {
            Close();
            _pending = () => Show(target, create(), placement);
            Timer.Start();
        };
        target.MouseLeave += (_, _) => Close();
        target.Unloaded += (_, _) => Close();
        target.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false)
                Close();
        };
    }

    private static void Show(FrameworkElement target, FrameworkElement? content, PlacementMode placement)
    {
        if (content is null || !target.IsMouseOver)
            return;
        _open = new Popup
        {
            PlacementTarget = target,
            Placement = placement,
            HorizontalOffset = placement == PlacementMode.Right ? 8 : 0,
            VerticalOffset = placement == PlacementMode.Top ? -8 : 0,
            AllowsTransparency = true,
            StaysOpen = true,
            IsHitTestVisible = false,
            Child = content,
            IsOpen = true,
        };
    }

    private static void Close()
    {
        Timer.Stop();
        _pending = null;
        if (_open is null)
            return;
        _open.IsOpen = false;
        _open.Child = null; // визуализатор внутри перестаёт быть видимым и останавливает свой таймер
        _open = null;
    }
}
