using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using YtmBar.Shell;

namespace YtmBar.Tests;

public sealed class WindowParkingTests
{
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    // 09.11.2026: развёрнутое окно после «закрыть в трей» оставалось развёрнутым для Windows и закрывалось со второго раза.
    // Окно в тесте полностью прозрачное, без значка и не активируется: на экране его не видно.
    [Fact]
    public void DropMaximized_HiddenMaximizedWindow_ParksOffscreenAndCanMaximizeAgain()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new Window
                {
                    Width = 800, Height = 600, Left = 100, Top = 100, WindowStyle = WindowStyle.None,
                    AllowsTransparency = true, Opacity = 0, ShowInTaskbar = false, ShowActivated = false,
                };
                window.Show();
                window.WindowState = WindowState.Maximized;
                Pump(window);
                var hwnd = new WindowInteropHelper(window).Handle;

                window.Hide();
                WindowParking.DropMaximized(window, -32000);
                window.WindowState = WindowState.Normal;
                window.Left = -32000;
                window.Top = -32000;
                window.Show();
                Pump(window);
                GetWindowRect(hwnd, out var parked);
                var parkedZoomed = IsZoomed(hwnd);

                window.Left = 100;
                window.Top = 100;
                window.WindowState = WindowState.Maximized;
                Pump(window);
                var backZoomed = IsZoomed(hwnd);
                window.Close();

                Assert.False(parkedZoomed);
                Assert.True(parked.Right < 0 && parked.Bottom < 0);
                Assert.True(backZoomed);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (error is not null)
            throw error;
    }

    private static void Pump(Window window) =>
        window.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
}
