using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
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
        QuickTips.Attach(this);
        _leaveWatch = new DispatcherTimer { Interval = LeavePoll };
        _leaveWatch.Tick += (_, _) => CheckLeave();
        MouseEnter += (_, _) => _leaveWatch.Start();
        Closed += (_, _) =>
        {
            _closed = true;
            _leaveWatch.Stop();
            Release();
        };
    }

    /// <summary>
    /// Остановить свои таймеры и отписаться от плеера. Окно, погибшее с Проводником, иначе продолжало бы работать
    /// впустую рядом с новым (аудит 31.10.2026). Может вызываться дважды.
    /// </summary>
    protected virtual void Release()
    {
    }

    // Окну внутри панели задач Windows присылает «мышь ушла» с задержкой до ~2 с, и подсветка наведения
    // висела бы всё это время. Пока мышь над окном, курсор проверяется сам, и уход сообщается сразу.
    private static readonly TimeSpan LeavePoll = TimeSpan.FromMilliseconds(50);
    private readonly DispatcherTimer _leaveWatch;

    private void CheckLeave()
    {
        if (!IsVisible || !Native.GetCursorPos(out var p) || !Native.GetWindowRect(Hwnd, out var r))
        {
            _leaveWatch.Stop();
            return;
        }
        if (p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom)
            return;
        _leaveWatch.Stop();
        Native.SendMessage(Hwnd, Native.WmMouseLeave, IntPtr.Zero, IntPtr.Zero);
    }

    public IntPtr Hwnd { get; private set; }

    /// <summary>Окно уничтожила Windows вместе с панелью задач (перезапуск Проводника): его нужно создать заново.</summary>
    public bool IsDestroyed => _closed || Hwnd != IntPtr.Zero && !Native.IsWindow(Hwnd);

    private bool _closed;

    /// <summary>Закрыть, не падая, если окно уже уничтожено.</summary>
    public void CloseQuietly()
    {
        if (_closed)
            return;
        try
        {
            Close();
        }
        catch (InvalidOperationException)
        {
            // окно уже закрыто изнутри WPF
        }
        finally
        {
            _leaveWatch.Stop();
            Release();
        }
    }

    /// <summary>Где окно стоит сейчас, в экранных пикселях; null, если скрыто.</summary>
    public Span? ScreenSpan { get; private set; }

    public void EnsureCreated()
    {
        Hwnd = new WindowInteropHelper(this).EnsureHandle();
        // Встроенные окна попадали в Alt+Tab отдельными программами, с белым окном вместо снимка (просьба владельца 04.11.2026).
        Native.MakeToolWindow(Hwnd);
    }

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
        DetachInputFrom(taskbar);
        return true;
    }

    // Дочернее окно чужого потока объединяет очередь ввода этого потока с потоком родителя. Главное окно живёт в том же
    // потоке, и панель задач переставала отличать его от себя: щелчок по кнопке открытого окна часто его не сворачивал
    // (запись 04.11.2026: сработало 2 раза из 6, активное окно у панели и программы совпадало).
    private void DetachInputFrom(IntPtr taskbar)
    {
        var taskbarThread = Native.GetWindowThreadProcessId(taskbar, IntPtr.Zero);
        if (!Native.AttachThreadInput(Native.GetCurrentThreadId(), taskbarThread, false))
            Log.Warn($"{Title}: очередь ввода не отсоединена от панели, код {Marshal.GetLastPInvokeError()}");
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
