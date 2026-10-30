using System.Threading;
using System.Windows;
using System.Windows.Threading;
using YtmBar.Core;
using YtmBar.Player;
using YtmBar.Shell;

namespace YtmBar;

public partial class App : Application
{
    private const string InstanceMutexName = "YtmBar.SingleInstance";
    private const string ShowEventName = "YtmBar.ShowWindow";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _showEvent;
    private SettingsService? _settings;
    private SessionTracker? _session;
    private MainWindow? _window;
    private TrayIcon? _tray;
    private TaskbarHost? _taskbar;
    private FlyoutWindow? _flyout;
    private VolumePopupWindow? _volumePopup;
    private readonly LikeHistory _likes = new();
    private PlayerBridge? _player;
    private bool _restored;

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

        _settings = new SettingsService(new SettingsStore(AppPaths.SettingsFile));
        _session = new SessionTracker(_settings.Current.LastSession);
        Autostart.Apply(_settings.Current.StartWithWindows);
        _settings.Changed += OnSettingsChanged;

        _window = new MainWindow();
        var menu = new SettingsMenu(_settings, _window.ShowFromTray, ExitApp, () => BarsColorsWindow.Edit(_settings));
        _tray = new TrayIcon(_window.ShowFromTray, ExitApp, menu);
        _flyout = new FlyoutWindow(new FlyoutActions(_window.ShowFromTray, ToggleMiniAsync, UndoAsync), _settings);
        _volumePopup = new VolumePopupWindow();
        var widget = new TaskbarWidget(new WidgetActions(ToggleFlyout, ToggleMiniAsync, menu.ShowAtCursor));
        _taskbar = new TaskbarHost(widget, new TaskbarBars(menu.ShowAtCursor, () => _settings.Update(s => s with { BarsCollapsed = !s.BarsCollapsed })), new TaskbarVolume(new VolumeBlockActions(ShowVolumeOnHover, () => _volumePopup?.HoverLeft(), ToggleVolumePopup)), _settings);

        _window.PlayerReady += (_, player) =>
        {
            _player = player;
            _tray.Attach(player);
            _taskbar.Attach(player);
            _flyout.Attach(player);
            _volumePopup.Attach(player);
            player.StateChanged += (_, state) =>
            {
                RememberSession(state);
                _likes.Observe(state);
            };
            player.CommandReceived += async (_, command) =>
            {
                if (command == PageCommand.ExitMini)
                    await ExitMiniAsync();
                else if (command == PageCommand.ToggleMini)
                    await ToggleMiniAsync();
                else if (command == PageCommand.ResetMini)
                    ResetMini();
                else if (command == PageCommand.ToggleFlyout)
                    ToggleFlyout();
                else if (command == PageCommand.Undo)
                    await UndoAsync();
                else if (command == PageCommand.ToggleVolume)
                    ToggleVolumePopup();
            };
        };
        _window.PageLoaded += async (_, _) => await OnPageLoadedAsync();
        _window.MiniCloseRequested += async (_, _) => await ExitMiniAsync();
        _window.MiniMoved += (_, rect) => _settings.SaveQuietly(s => s with
        {
            MiniLeft = rect.Left,
            MiniTop = rect.Top,
            MiniWidth = rect.Width,
            MiniHeight = rect.Height,
        });

        // --tray: запуск вместе с Windows, окно не показываем.
        if (e.Args.Contains(Autostart.TrayArgument))
            _window.ShowHiddenForStartup();
        else
            _window.Show();
        _taskbar.Start();
        await _window.InitializeAsync();
        Log.Info("Запуск");
    }

    private async Task OnPageLoadedAsync()
    {
        if (_player is null || _settings is null)
            return;
        await _player.SetAudioOnlyAsync(!_settings.Current.ShowVideo);
        // Последний трек открывается один раз за запуск: на паузе и с той же секунды.
        if (!_restored && _settings.Current.LastSession is { IsValid: true } last)
        {
            _restored = true;
            await _player.RestoreAsync(last);
        }
        _restored = true;
    }

    private void RememberSession(PlayerState state)
    {
        if (_session?.Next(state, DateTime.Now) is { } next)
            _settings?.SaveSession(next);
    }

    private async void OnSettingsChanged(object? sender, AppSettings settings)
    {
        Autostart.Apply(settings.StartWithWindows);
        if (_player is not null)
            await _player.SetAudioOnlyAsync(!settings.ShowVideo);
    }

    private async Task ToggleMiniAsync()
    {
        if (_window is null || _player is null || _taskbar is null)
            return;
        if (_window.IsMini)
        {
            await ExitMiniAsync();
            return;
        }
        if (_taskbar.MiniScreenRect() is not { } aboveWidget)
        {
            Log.Warn("Мини-экран: виджет ещё не на панели задач");
            return;
        }
        // Туда, куда его перетащили в прошлый раз, если это место ещё на экране.
        var screens = System.Windows.Forms.Screen.AllScreens
            .Select(s => new PixelRect(s.WorkingArea.Left, s.WorkingArea.Top, s.WorkingArea.Width, s.WorkingArea.Height));
        var rect = MiniPlacement.Choose(_settings!.Current, aboveWidget, screens);
        await _player.SetMiniAsync(true);
        _window.EnterMini(rect);
    }

    // Кнопка в левом верхнем углу мини-экрана: забыть место и размер, вернуть над виджет.
    private void ResetMini()
    {
        _settings?.SaveQuietly(s => s with { MiniLeft = null, MiniTop = null, MiniWidth = null, MiniHeight = null });
        if (_taskbar?.MiniScreenRect() is { } rect)
            _window?.MoveMini(rect);
    }

    // Ctrl+Z: вернуть отметку «нравится/не нравится» текущей песни, какой она была до последнего изменения.
    private async Task UndoAsync()
    {
        if (_player is null || _likes.Undo(_player.State) is not { } button)
            return;
        await (button == LikeButton.Like ? _player.LikeAsync() : _player.DislikeAsync());
    }

    private void ShowVolumeOnHover()
    {
        if (_volumePopup is not null && _taskbar?.VolumePlacement() is { } placement)
            _volumePopup.ShowForHover(placement.Block, placement.WorkArea);
    }

    private void ToggleVolumePopup()
    {
        if (_volumePopup is null || _taskbar?.VolumePlacement() is not { } placement)
            return;
        _volumePopup.Toggle(placement.Block, placement.WorkArea);
    }

    private void ToggleFlyout()
    {
        if (_flyout is null || _taskbar?.WidgetPlacement() is not { } placement)
            return;
        _flyout.ApplyInk(SystemTheme.IsTaskbarLight());
        _flyout.Toggle(placement.Widget, placement.WorkArea);
    }

    private async Task ExitMiniAsync()
    {
        if (_window is null || _player is null || !_window.IsMini)
            return;
        _window.ExitMini();
        await _player.SetMiniAsync(false);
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
        // Точная секунда на выходе, а не та, что была сохранена до 15 секунд назад.
        if (_player?.State is { HasTrack: true } state)
        {
            var last = new LastSession(state.VideoId, state.PlaylistId, state.Position);
            if (last.IsValid)
                _settings?.SaveSession(last);
        }
        _tray?.Dispose();
        _tray = null;
        _taskbar?.Close();
        _flyout?.Close();
        _volumePopup?.Close();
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
