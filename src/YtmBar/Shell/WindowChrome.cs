using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace YtmBar.Shell;

/// <summary>Оформление окон средствами Windows 11 (DWM): тёмный заголовок, Mica, скругление, цвет рамки.</summary>
public static partial class WindowChrome
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaSystemBackdropType = 38;
    private const int BackdropMica = 2;
    private const int CornerDefault = 0;
    private const int CornerRound = 2;
    private const uint ColorDefault = 0xFFFFFFFF;
    // Лёгкая серая рамка мини-экрана, COLORREF = 0x00BBGGRR.
    private const uint MiniBorder = 0x00585858;

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    [LibraryImport("dwmapi.dll", EntryPoint = "DwmSetWindowAttribute")]
    private static partial int DwmSetWindowAttributeUInt(IntPtr hwnd, int attribute, ref uint value, int size);

    private const int DwmwaTransitionsForceDisabled = 3;

    /// <summary>Без плавного появления и исчезновения окна: всплывашка у панели должна пропадать сразу.</summary>
    public static void DisableTransitions(IntPtr hwnd)
    {
        var off = 1;
        _ = DwmSetWindowAttribute(hwnd, DwmwaTransitionsForceDisabled, ref off, sizeof(int));
    }

    // Ошибки DWM игнорируются намеренно: на старых сборках Windows просто останется обычное оформление.
    public static void ApplyDark(Window window)
    {
        var hwnd = new WindowInteropHelper(window).EnsureHandle();
        var dark = 1;
        var mica = BackdropMica;
        _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
        _ = DwmSetWindowAttribute(hwnd, DwmwaSystemBackdropType, ref mica, sizeof(int));
    }

    /// <summary>Мини-экран: скруглённые углы и тонкая светлая рамка; false возвращает обычный вид.</summary>
    public static void ApplyMiniFrame(Window window, bool on)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var corner = on ? CornerRound : CornerDefault;
        var border = on ? MiniBorder : ColorDefault;
        _ = DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corner, sizeof(int));
        _ = DwmSetWindowAttributeUInt(hwnd, DwmwaBorderColor, ref border, sizeof(uint));
    }
}
