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
}
