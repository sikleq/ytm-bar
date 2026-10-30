using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace YtmBar.Shell;

/// <summary>Иконка приложения из Assets/app.ico (эквалайзер на градиенте «закат», tools/gen_app_icon.py).</summary>
public static class AppIcon
{
    private static readonly Uri IconUri = new("pack://application:,,,/Assets/app.ico", UriKind.Absolute);

    /// <summary>Для окна: WPF сам выбирает подходящий размер из .ico.</summary>
    public static ImageSource Image() => BitmapFrame.Create(IconUri);

    /// <summary>Для трея: кадр размера маленькой системной иконки (16 при 100%, 20 при 125% и т.д.).</summary>
    public static Drawing.Icon TrayIcon()
    {
        var info = Application.GetResourceStream(IconUri)
            ?? throw new InvalidOperationException("Нет ресурса Assets/app.ico");
        using var stream = info.Stream;
        return new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
    }
}
