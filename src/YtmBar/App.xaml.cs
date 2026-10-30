using System.Threading;
using System.Windows;
using System.Windows.Threading;
using YtmBar.Core;
using YtmBar.Shell;

namespace YtmBar;

public partial class App : Application
{
    private const string InstanceMutexName = "YtmBar.SingleInstance";
    private const string ShowEventName = "YtmBar.ShowWindow";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _showEvent;
    private MainWindow? _window;
    private TrayIcon? _tray;
    private TaskbarWidget? _widget;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instanceMutex = new Mutex(true, InstanceMutexName, out var isFirst);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        if (!isFirst)
        {
            // Приложение уже запущено: просим его показать окно и выходим.
            _showEvent.Set();
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnUnhandledException;
        ListenForShowRequests(_showEvent);

        _window = new MainWindow();
        _tray = new TrayIcon(_window.ShowFromTray, ExitApp);
        _widget = new TaskbarWidget(_window.Toggle);
        _window.PlayerReady += (_, player) =>
        {
            _tray.Attach(player);
            _widget.Attach(player);
        };
        _window.Show();
        _widget.Start();
        await _window.InitializeAsync();
        Log.Info("Запуск");
    }

    private void ListenForShowRequests(EventWaitHandle showEvent)
    {
        var thread = new Thread(() =>
        {
            while (showEvent.WaitOne())
                Dispatcher.BeginInvoke(() => _window?.ShowFromTray());
        })
        { IsBackground = true, Name = "ShowWindowListener" };
        thread.Start();
    }

    private void ExitApp()
    {
        _tray?.Dispose();
        _tray = null;
        _widget?.Close();
        _window?.CloseForExit();
        Shutdown();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("Необработанная ошибка", e.Exception);
        MessageBox.Show($"Произошла ошибка, подробности в журнале:\n{AppPaths.LogFile}", "YTM Bar",
            MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _showEvent?.Dispose();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
