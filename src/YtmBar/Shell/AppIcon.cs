using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace YtmBar.Shell;

/// <summary>
/// Иконка приложения из Assets/app.ico (тающая пластинка под звёздным небом, tools/gen_app_icon.py)
/// и её вариант для трея на паузе — Assets/app-paused.ico.
/// </summary>
public static class AppIcon
{
    private static readonly Uri IconUri = new("pack://application:,,,/YtmBar;component/Assets/app.ico", UriKind.Absolute);
    private static readonly Uri PausedIconUri = new("pack://application:,,,/YtmBar;component/Assets/app-paused.ico", UriKind.Absolute);

    /// <summary>Для окна: WPF сам выбирает подходящий размер из .ico.</summary>
    public static ImageSource Image() => BitmapFrame.Create(IconUri);

    /// <summary>Для трея: кадр размера маленькой системной иконки (16 при 100%, 20 при 125% и т.д.).</summary>
    public static Drawing.Icon TrayIcon(bool paused = false)
    {
        var uri = paused ? PausedIconUri : IconUri;
        var info = Application.GetResourceStream(uri)
            ?? throw new InvalidOperationException($"Нет ресурса {uri}");
        using var stream = info.Stream;
        return new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
    }
}
