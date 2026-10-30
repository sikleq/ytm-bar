using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace YtmBar.Shell;

/// <summary>Тёмный заголовок и фон Mica от Windows 11 (DWM).</summary>
public static partial class WindowChrome
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaSystemBackdropType = 38;
    private const int BackdropMica = 2;

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void ApplyDark(Window window)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        var dark = 1;
        var mica = BackdropMica;
        // Ошибки игнорируются намеренно: на старых сборках Windows просто останется обычный заголовок.
        _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
        _ = DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref mica, sizeof(int));
    }
}
