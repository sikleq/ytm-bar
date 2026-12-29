using System.Runtime.InteropServices;

namespace YtmBar.Core;

/// <summary>
/// Что делать, когда сломалась отрисовка WPF. Такое бывает, когда падает системный dwm.exe или видеодрайвер: 01.11.2026 dwm упал
/// от нехватки памяти, и окна программы до её перезапуска бросали UCEERR_RENDERTHREADFAILURE. Сама отрисовка не восстанавливается.
/// </summary>
public static class RenderRecovery
{
    /// <summary>UCEERR_RENDERTHREADFAILURE.</summary>
    private const int RenderThreadFailure = unchecked((int)0x88980406);

    /// <summary>Сбой меньше чем через столько после самоперезапуска: перезапуск не помог, и повторять его по кругу нельзя.</summary>
    public static readonly TimeSpan MinUptimeAfterRestart = TimeSpan.FromMinutes(1);

    public static bool IsRenderFailure(Exception? error)
    {
        for (var e = error; e is not null; e = e.InnerException)
        {
            if (e is COMException { HResult: RenderThreadFailure })
                return true;
        }
        return false;
    }

    public static bool ShouldRestart(Exception error, bool restartedBefore, TimeSpan uptime) =>
        IsRenderFailure(error) && (!restartedBefore || uptime >= MinUptimeAfterRestart);

    /// <summary>После перезапуска из-за нехватки памяти следующий — не раньше: память могла ещё не освободиться.</summary>
    public static readonly TimeSpan MinUptimeAfterMemoryRestart = TimeSpan.FromMinutes(10);

    private static readonly string[] RenderFrames =
        ["System.Windows.Interop.HwndTarget", "System.Windows.Media.Composition.DUCE", "System.Windows.Media.MediaContext"];

    /// <summary>
    /// Та же поломка под видом «не хватает памяти»: 25.12.2026 dwm упал в 22:26:10, и отрисовка окон почти два часа бросала
    /// OutOfMemoryException (111 раз). Обычная нехватка памяти, не из отрисовки, сюда не относится.
    /// </summary>
    public static bool IsRenderMemoryFailure(Exception? error)
    {
        for (var e = error; e is not null; e = e.InnerException)
        {
            if (e is OutOfMemoryException && e.StackTrace is { } stack && RenderFrames.Any(f => stack.Contains(f, StringComparison.Ordinal)))
                return true;
        }
        return false;
    }

    public static bool ShouldRestartAfterMemoryFailure(bool restartedBefore, TimeSpan uptime) =>
        !restartedBefore || uptime >= MinUptimeAfterMemoryRestart;
}

/// <summary>Один сбой отрисовки из-за памяти может пройти сам; несколько подряд за минуту — уже нет.</summary>
public sealed class RenderFailureWatch
{
    public const int Limit = 3;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(1);
    private readonly Queue<DateTime> _hits = new();

    /// <summary>Записать сбой; true — их набралось <see cref="Limit"/> за <see cref="Window"/>.</summary>
    public bool Hit(DateTime now)
    {
        _hits.Enqueue(now);
        while (now - _hits.Peek() > Window)
            _hits.Dequeue();
        return _hits.Count >= Limit;
    }
}
