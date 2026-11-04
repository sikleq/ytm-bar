using System.Runtime.InteropServices;
using System.Windows.Threading;
using YtmBar.Shell;

namespace YtmBar.Tests;

public sealed class TaskbarChildWindowTests
{
    private const int GwlExStyle = -20;
    private const long WsExToolWindow = 0x80;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    // Окна на панели задач не должны попадать в Alt+Tab отдельными программами (04.11.2026). Окно только создаётся, на экран не выходит.
    [Fact]
    public void CreatedWindow_IsToolWindow()
    {
        long exStyle = 0;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var window = new TaskbarChildWindow();
                window.EnsureCreated();
                exStyle = (long)GetWindowLongPtr(window.Hwnd, GwlExStyle);
                window.CloseQuietly();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(failure);
        Assert.NotEqual(0, exStyle & WsExToolWindow);
    }
}
