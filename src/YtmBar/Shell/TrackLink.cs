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
        var icon = button.Content;
        var tip = button.ToolTip;
        button.Content = button.FindResource("Icon.Check");
        button.Foreground = (System.Windows.Media.Brush)button.FindResource("Active");
        button.ToolTip = "Ссылка скопирована";
        var timer = new DispatcherTimer { Interval = DoneShown };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            button.Content = icon;
            button.ClearValue(Control.ForegroundProperty);
            button.ToolTip = tip;
        };
        timer.Start();
    }
}
