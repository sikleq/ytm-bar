using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace YtmBar.Shell;

/// <summary>Значок приложения: красный круг с нотой (Material Symbols «music_note»). Рисуется в коде, без файлов.</summary>
public static class AppIcon
{
    private static readonly Color Red = Color.FromRgb(0xFF, 0x00, 0x33);

    public static ImageSource Image(int size = 64) => Render(size);

    /// <summary>Значок для трея. Вызывать один раз: дескриптор живёт до выхода из приложения.</summary>
    public static Drawing.Icon TrayIcon(int size = 32)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Render(size)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        stream.Position = 0;
        using var bitmap = new Drawing.Bitmap(stream);
        return Drawing.Icon.FromHandle(bitmap.GetHicon());
    }

    private static BitmapSource Render(int size)
    {
        var note = (Geometry)Application.Current.FindResource("Icon.MusicNote");
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawEllipse(new SolidColorBrush(Red), null, new Point(size / 2.0, size / 2.0), size / 2.0, size / 2.0);
            var scale = size * 0.62 / 960.0;
            var offset = (size - 960 * scale) / 2;
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, offset, offset));
            dc.DrawGeometry(Brushes.White, null, note);
            dc.Pop();
        }
        var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }
}
