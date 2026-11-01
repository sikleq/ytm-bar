using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>Ссылка на песню в буфер обмена; кнопка на миг показывает галочку.</summary>
internal static class TrackLink
{
    private static readonly TimeSpan DoneShown = TimeSpan.FromSeconds(1.2);
    // Обычный вид кнопки на время галочки. Второй щелчок за это время только продлевает её: иначе галочка запомнилась бы как обычный вид.
    private static readonly ConditionalWeakTable<Button, DoneMark> Marks = [];

    private sealed record DoneMark(object Icon, object Tip, DispatcherTimer Timer);

    public static void Copy(Button button, string videoId)
    {
        if (YtmUrls.ShareLink(videoId) is not { } link)
            return;
        try
        {
            Clipboard.SetDataObject(link, copy: true);
        }
        catch (ExternalException ex)
        {
            // Буфер занят другой программой: Windows отдаёт его по одной.
            Log.Warn($"Ссылка не скопировалась: {ex.Message}");
            return;
        }
        ShowDone(button);
    }

    private static void ShowDone(Button button)
    {
        if (Marks.TryGetValue(button, out var shown))
        {
            shown.Timer.Stop();
            shown.Timer.Start();
            return;
        }
        var timer = new DispatcherTimer { Interval = DoneShown };
        var mark = new DoneMark(button.Content, button.ToolTip, timer);
        Marks.Add(button, mark);
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Marks.Remove(button);
            button.Content = mark.Icon;
            button.ClearValue(Control.ForegroundProperty);
            button.ToolTip = mark.Tip;
        };
        button.Content = button.FindResource("Icon.Check");
        button.Foreground = (System.Windows.Media.Brush)button.FindResource("Active");
        button.ToolTip = "Ссылка скопирована";
        timer.Start();
    }
}
