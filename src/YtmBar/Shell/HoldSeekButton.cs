using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>Короткий щелчок переключает песню как обычно, зажатая кнопка перематывает, пока её не отпустят.</summary>
internal static class HoldSeekButton
{
    private static readonly TimeSpan HoldDelay = TimeSpan.FromMilliseconds(400);

    public static void Attach(Button button, int direction, Func<PlayerState> state, Func<int, Task> seek)
    {
        var timer = new DispatcherTimer();
        var seeking = false;
        var target = 0;
        var tick = 0;
        timer.Tick += async (_, _) =>
        {
            var now = state();
            if (!seeking)
            {
                seeking = true;
                target = now.Position;
                tick = 0;
                timer.Interval = TimeSpan.FromMilliseconds(HoldSeek.TickMs);
            }
            target = HoldSeek.Next(target, direction, tick++, now.Duration);
            await seek(target);
        };
        button.PreviewMouseLeftButtonDown += (_, _) =>
        {
            seeking = false;
            timer.Interval = HoldDelay;
            if (state().Duration > 0)
                timer.Start();
        };
        button.PreviewMouseLeftButtonUp += (_, e) =>
        {
            timer.Stop();
            if (!seeking)
                return;
            // Перематывали: щелчка не будет, песня не переключится. Без захвата мыши кнопка перестаёт быть нажатой.
            seeking = false;
            e.Handled = true;
            button.ReleaseMouseCapture();
        };
        button.LostMouseCapture += (_, _) => timer.Stop();
    }
}
