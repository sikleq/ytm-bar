using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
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
    private readonly TrackHistory _history = new();
    private PlayerBridge? _player;
    private GlobalHotkeys? _hotkeys;
    private readonly SleepTimer _sleep = new();
    private DispatcherTimer? _sleepTick;
    private bool _restored;
    private bool _restoreAsked;
    private bool _resumeMini;
    private string[] _startArgs = [];
    private bool _autostartApplied;
    private bool _errorShown;
    private string _lastErrorText = "";
    private readonly RenderFailureWatch _renderFailures = new();

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _instanceMutex = new Mutex(true, InstanceMutexName, out var isFirst);
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        if (!isFirst)
        {
            // Приложение уже запущено: просим его показать окно и выходим.
            if (Autostart.AsksToShowWindow(e.Args))
                _showEvent.Set();
            Shutdown();
            return;
        }

        _startArgs = e.Args;
        // Чтобы при автозапуске отделить запуск самой программы от запуска браузера: 04.11.2026 между заданием и первой записью прошло 63 с.
        Log.Info($"Программа стартует, процесс создан в {System.Diagnostics.Process.GetCurrentProcess().StartTime:HH:mm:ss}");
        DispatcherUnhandledException += OnUnhandledException;
        // Падения вне окна (фоновые потоки, забытые задачи) тоже в журнал: иначе программа исчезала бы без следа.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error($"Программа упала (фоновый поток){(args.IsTerminating ? ", закрывается" : "")}", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Ошибка в фоновой задаче", args.Exception);
            args.SetObserved();
        };
        ListenForShowRequests(_showEvent);

        var store = new SettingsStore(AppPaths.SettingsFile);
        // Первый запуск: автозапуск нужен не всем. Установщик ставит ярлык в «Автозагрузку», только если его выбрали;
        // portable-версия себя не прописывает (её папку могут унести на флешке).
        if (!System.IO.File.Exists(AppPaths.SettingsFile))
            store.Save(new AppSettings { StartWithWindows = !AppPaths.IsPortable && Autostart.IsEnabled() });
        ApplyInstallerTheme(store);
        _settings = new SettingsService(store);
        _session = new SessionTracker(_settings.Current.LastSession, DateTime.Now);
        SessionEnding += (_, _) =>
        {
            _sessionEndingAt = DateTime.UtcNow;
            SaveExactSession();
        };
        _autostartApplied = _settings.Current.StartWithWindows;
        Autostart.Apply(_autostartApplied);
        _settings.Changed += OnSettingsChanged;

        _window = new MainWindow();
        PerfProbe.Start(_window);
        var menu = new SettingsMenu(_settings, ShowMainWindow, ExitApp, () => BarsColorsWindow.Edit(_settings),
            ToggleHistory, ShowSettingsPage, OpenDataFolder, mode => _taskbar?.BarsPreview(mode),
            new EditorScene(() => _player?.State ?? PlayerState.Empty, () => _taskbar?.CurrentLook, () => _taskbar?.WidgetCompact ?? true),
            new SleepControl(_sleep, () => _player?.State.VideoId ?? ""), () => _taskbar?.MaxBarsWidthDip ?? Tuning.BarsWidthMax);
        _hotkeys = new GlobalHotkeys();
        _hotkeys.Pressed += OnHotkey;
        _hotkeys.Apply(_settings.Current);
        VolumePopupWindow.WheelStep = HotkeyMap.VolumeStepOf(_settings.Current);
        menu.SuspendHotkeys = suspended => _hotkeys.Suspended = suspended;
        menu.HotkeyBusy = action => _hotkeys.IsBusy(action);
        _sleepTick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _sleepTick.Tick += (_, _) => CheckSleep();
        _sleep.Changed += (_, _) =>
        {
            _sleepTick.IsEnabled = _sleep.Choice != SleepChoice.Off;
            // Выключили посреди затихания: громкость возвращается сразу.
            if (_sleep.Choice == SleepChoice.Off)
                CheckSleep();
        };
        _window.AttachSettings(menu, _settings);
        _tray = new TrayIcon(ShowMainWindow, menu);
        _flyout = new FlyoutWindow(new FlyoutActions(ShowMainWindow, ToggleMiniAsync, UndoAsync), _settings);
        _volumePopup = new VolumePopupWindow();
        _taskbar = new TaskbarHost(new TaskbarParts(
            () => new TaskbarWidget(new WidgetActions(ToggleFlyout, ToggleMiniAsync, menu.ShowAtCursor, ToggleHistory)),
            () => new TaskbarBars(menu.ShowBarsMenu, () => _settings.Update(s => s with { BarsCollapsed = !s.BarsCollapsed })),
            () => new TaskbarVolume(new VolumeBlockActions(ShowVolumeOnHover, () => _volumePopup?.HoverLeft(), ToggleVolumePopup))),
            _settings);

        _window.PlayerReady += (_, player) =>
        {
            _player = player;
            _pageLava ??= new PageLava(
                () => _window is { IsVisible: true, IsParked: false, IsMini: false } w && w.WindowState != WindowState.Minimized,
                () => _settings.Current, () => player.State, () => _taskbar?.CurrentLook?.CoverColors ?? [], player.PostLavaFrame);
            _tray.Attach(player);
            _taskbar.Attach(player);
            _flyout.Attach(player);
            _volumePopup.Attach(player);
            player.StateChanged += (_, state) =>
            {
                RememberSession(state);
                RememberMuted(state);
                _history.Observe(state, DateTime.Now);
                ResumeAfterRestart(player, state);
                CheckSleep();
                CheckTrackToast(state);
            };
            player.LikeFailed += (_, videoId) => _history.UndoFailed(videoId, DateTime.Now);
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
                else if (command == PageCommand.ShowHistory)
                    menu.ShowHistory();
                else if (command == PageCommand.ShowSettings)
                    ShowSettingsPage();
                else if (command == PageCommand.ToggleMiniOnTop)
                    await ToggleMiniOnTopAsync();
                else if (command == PageCommand.ReactLike)
                    _taskbar.ShowReaction(LikeStatus.Like);
                else if (command == PageCommand.ReactDislike)
                    _taskbar.ShowReaction(LikeStatus.Dislike);
            };
        };
        _window.PageLoaded += async (_, _) => await OnPageLoadedAsync();
        // Не из самого события браузера: перезапуск закрывает процесс, пока браузер ждёт ответа.
        _window.BrowserFailed += (_, kind) => Dispatcher.BeginInvoke(() => OnBrowserFailed(kind));
        _window.MiniCloseRequested += async (_, _) => await ExitMiniAsync();
        _window.ClosedToTray += async (_, _) =>
        {
            if (_resumeMini)
                await EnterMiniAsync();
        };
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
        var watchdog = WatchBrowserStart(e.Args);
        await _window.InitializeAsync();
        watchdog.Stop();
        Log.Info($"Запуск: {StartupInfo.Describe(e.Args)}");
    }

    // Установщик спросил о теме и записал ответ в папку данных. Файл одноразовый: дальше тему меняют в меню настроек.
    private static void ApplyInstallerTheme(SettingsStore store)
    {
        var file = System.IO.Path.Combine(AppPaths.DataRoot, InstallTheme.FileName);
        try
        {
            if (!System.IO.File.Exists(file))
                return;
            if (InstallTheme.ParseGlass(System.IO.File.ReadAllText(file)) is { } glass)
                store.Save(store.Load() with { GlassWidgets = glass });
            System.IO.File.Delete(file);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Не удалось прочитать тему от установщика: {ex.Message}");
        }
    }

    private const string RestartedArgument = "--restarted";
    private const string ResumePlayingArgument = "--resume-playing";
    private const string ResumeMutedArgument = "--resume-muted";
    private static readonly TimeSpan BrowserStartLimit = TimeSpan.FromSeconds(45);

    // При входе в Windows 31.10.2026 встроенный браузер запустился, но так и не открыл страницу: окно было чёрным,
    // виджета на панели не было, а запуск вручную с --tray сразу работал. Если браузер не готов за 45 с,
    // программа один раз перезапускается сама.
    private DispatcherTimer WatchBrowserStart(string[] args)
    {
        var timer = new DispatcherTimer { Interval = BrowserStartLimit };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (args.Contains(RestartedArgument))
            {
                Log.Error($"Встроенный браузер не готов за {BrowserStartLimit.TotalSeconds:0} с и после перезапуска");
                return;
            }
            Log.Warn($"Встроенный браузер не готов за {BrowserStartLimit.TotalSeconds:0} с — перезапускаю программу");
            Restart(args.Contains(Autostart.TrayArgument));
        };
        timer.Start();
        return timer;
    }

    /// <param name="resumePlaying">Песня играла: продолжить её, а не остановиться на паузе, как при обычном запуске.</param>
    /// <param name="resumeMuted">Звук был выключен: страница этого не запоминает, и музыка зазвучала бы сама.</param>
    private void Restart(bool toTray, bool resumePlaying = false, bool resumeMuted = false)
    {
        if (Environment.ProcessPath is not { } exe)
            return;
        // Новая копия не должна увидеть старую и выйти: «одна копия» отпускается до её запуска.
        SaveExactSession();
        _instanceMutex?.ReleaseMutex();
        _instanceMutex?.Dispose();
        _instanceMutex = null;
        var args = toTray ? $"{Autostart.TrayArgument} {RestartedArgument}" : RestartedArgument;
        if (resumePlaying)
            args += $" {ResumePlayingArgument}";
        if (resumeMuted)
            args += $" {ResumeMutedArgument}";
        // Посреди затихания музыку не продолжаем (см. RestartAfterFailure), и таймер новой копии не нужен.
        args += !_resumed && _sleep.Choice == SleepChoice.Off
            ? RestartArguments.Again(_startArgs)
            : RestartArguments.Format(_fadeFrom, _fadeFrom is null ? _sleep : new SleepTimer(), DateTime.Now);
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, args) { UseShellExecute = false });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or OutOfMemoryException)
        {
            // Нет памяти на новый процесс: эта копия работает дальше и снова считается единственной.
            Log.Error("Перезапуск не удался, программа продолжает работать", ex);
            _instanceMutex = new Mutex(true, InstanceMutexName, out _);
            return;
        }
        _hotkeys?.Dispose();
        _hotkeys = null;
        _sleepTick?.Stop();
        _tray?.Dispose();
        _tray = null;
        // Без обычного закрытия окон: зависший запуск браузера при закрытии окна бросает E_ABORT, и старая копия
        // оставалась висеть с окном ошибки (проверка 31.10.2026).
        Environment.Exit(0);
    }

    private bool RestartedBefore => _startArgs.Contains(RestartedArgument);

    private static TimeSpan Uptime => DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime;

    // Сбой, который сам не пройдёт: новая копия вернёт песню, паузу и выключенный звук.
    private void RestartAfterFailure() =>
        // Таймер сна уже затихал: человек засыпает, новая копия останется на паузе.
        Restart(_window is null || _window.IsParked || _window.IsMini, _player?.State.Playing == true && _fadeFrom is null,
            _player?.State is { Muted: true, Restoring: false }); // на время восстановления звук выключает сама программа

    // Windows, выключаясь, может закрыть браузер раньше программы. Не флаг, а время: выключение могут отменить.
    private static readonly TimeSpan SessionEndingWait = TimeSpan.FromMinutes(1);
    private DateTime _sessionEndingAt = DateTime.MinValue;

    private void OnBrowserFailed(CoreWebView2ProcessFailedKind kind)
    {
        if (_quitting || DateTime.UtcNow - _sessionEndingAt < SessionEndingWait)
            return;
        if (!BrowserRecovery.ShouldRestart(kind, RestartedBefore, Uptime))
            return;
        Log.Warn("Страница музыки упала: перезапускаю программу");
        RestartAfterFailure();
    }

    private async Task OnPageLoadedAsync()
    {
        if (_player is null || _settings is null)
            return;
        await _player.SetAudioOnlyAsync(!_settings.Current.ShowVideo);
        await _player.SetGlassPageAsync(_settings.Current is { GlassWidgets: true, GlassPage: true });
        await _player.SetPageLavaAsync(PageLava.Wanted(_settings.Current), _settings.Current.PageLavaPercent);
        _pageLava?.Invalidate();
        await _player.SetPageButtonsAsync(_settings.Current.PageButtons);
        await _player.SetAccentAsync(_taskbar?.AccentHex ?? "");
        // Последний трек открывается один раз за запуск: на паузе и с той же секунды.
        if (!_restored && _settings.Current.LastSession is { IsValid: true } last)
        {
            _restored = true;
            await _player.RestoreAsync(last, _startArgs.Contains(ResumePlayingArgument),
                _startArgs.Contains(ResumeMutedArgument) || _settings.Current.LastMuted);
        }
        _restored = true;
        _restoreAsked = true;
    }

    private void RememberMuted(PlayerState state)
    {
        if (_settings is { } settings && AppSettings.ShouldRememberMuted(state, settings.Current.LastMuted, _restoreAsked))
            settings.SaveQuietly(s => s with { LastMuted = state.Muted });
    }

    private void RememberSession(PlayerState state)
    {
        // До команды странице флага восстановления ещё нет, а песня сайта уже может прийти.
        if (_restoreAsked && _session?.Next(state, DateTime.Now) is { } next)
            _settings?.SaveSession(next);
    }

    private async void OnHotkey(HotkeyAction action)
    {
        // Окна открываются и без готовой страницы; управление музыкой — только с ней.
        switch (action)
        {
            case HotkeyAction.ShowWindow:
                ShowMainWindow();
                return;
            case HotkeyAction.ToggleFlyout:
                ToggleFlyout();
                return;
            case HotkeyAction.SleepTimer:
                ToggleSleepTimer();
                return;
        }
        if (_player is not { } player || _settings is not { } settings)
            return;
        try
        {
            var current = settings.Current;
            var seek = HotkeyMap.SeekStepOf(current);
            var step = HotkeyMap.VolumeStepOf(current);
            _ = action switch
            {
                HotkeyAction.PlayPause => await player.PlayPauseAsync(),
                HotkeyAction.Next => await player.NextAsync(),
                HotkeyAction.Previous => await player.PreviousAsync(),
                HotkeyAction.VolumeUp => await player.SetVolumeAsync(player.State.Volume + step),
                HotkeyAction.VolumeDown => await player.SetVolumeAsync(player.State.Volume - step),
                HotkeyAction.Mute => await player.ToggleMuteAsync(),
                HotkeyAction.SeekForward => await player.SeekAsync((int)player.State.Position + seek),
                HotkeyAction.SeekBack => await player.SeekAsync((int)player.State.Position - seek),
                HotkeyAction.Shuffle => await player.ShuffleAsync(),
                HotkeyAction.Repeat => await player.CycleRepeatAsync(),
                HotkeyAction.Like => await player.LikeAsync(),
                HotkeyAction.Dislike => await player.DislikeAsync(),
                HotkeyAction.ToggleMini => await ToggleMiniFromHotkeyAsync(),
                _ => false,
            };
        }
        catch (Exception ex)
        {
            Log.Error($"Сочетание клавиш «{action}» не выполнено", ex);
        }
    }

    private async Task<bool> ToggleMiniFromHotkeyAsync()
    {
        await ToggleMiniAsync();
        return true;
    }

    // Сочетание таймера: идёт — выключить, нет — включить на своё время из вкладки.
    private void ToggleSleepTimer()
    {
        if (_sleep.Choice != SleepChoice.Off)
            _sleep.Stop(DateTime.Now);
        else
            _sleep.Set(SleepChoice.Minutes, _settings?.Current.SleepCustomMinutes ?? 30, DateTime.Now, _player?.State.VideoId ?? "");
        Log.Info(_sleep.Choice == SleepChoice.Off ? "Таймер сна выключен сочетанием" : $"Таймер сна: {_sleep.Amount} мин (сочетание)");
    }

    private PageLava? _pageLava;
    private TrackToastWindow? _toast;
    private SeenSong? _toastSeen;

    // Новая песня — карточка над виджетом. Первая песня после запуска (её восстанавливают) и песня на паузе не в счёт.
    // Трек сменился на свой клип (другой videoId) — та же песня: карточки нет, запоминаем новый номер.
    private void CheckTrackToast(PlayerState state)
    {
        if (!state.HasTrack || state.TitleLate || state.VideoId == _toastSeen?.VideoId || !(state.Playing || state.Restoring || _toastSeen is null))
            return;
        var seen = _toastSeen;
        _toastSeen = SeenSong.Of(state);
        if (_settings is not { } settings || _taskbar?.WidgetPlacement() is not { } placement)
            return;
        var playerOpen = _flyout?.IsVisible == true || _window?.IsActive == true;
        if (!TrackToast.ShouldShow(settings.Current, state, seen, playerOpen, TrackToastWindow.UserIsBusy()))
            return;
        _toast ??= new TrackToastWindow(ToggleFlyout);
        _toast.ShowTrack(state, placement.Widget, placement.WorkArea, TrackToast.Duration(settings.Current));
    }

    private bool _resumed;

    // Один раз за запуск, когда песня уже восстановлена: до этого сайт показывает свою прошлую, и таймер посчитал бы её.
    private async void ResumeAfterRestart(PlayerBridge player, PlayerState state)
    {
        if (_resumed || !_restoreAsked || !state.HasTrack || state.Restoring)
            return;
        _resumed = true;
        if (RestartArguments.Sleep(_startArgs) is { } sleep)
            _sleep.Set(sleep.Choice, sleep.Amount, DateTime.Now, state.VideoId);
        if (RestartArguments.Volume(_startArgs) is { } volume)
            await player.SetVolumeAsync(volume, keepMuted: true);
    }

    // Громкость до затихания: вернуть её после паузы или когда таймер выключили посреди затихания.
    private int? _fadeFrom;

    // Идёт пауза по таймеру. Таймер при этом выключается и сам зовёт CheckSleep: тот вернул бы громкость ещё до паузы.
    private bool _sleepPausing;

    private bool SleepDue(PlayerBridge player, DateTime now)
    {
        _sleepPausing = true;
        var due = _sleep.Due(now, SeenSong.Of(player.State));
        _sleepPausing = due;
        return due;
    }

    private async void CheckSleep()
    {
        if (_player is not { } player || _sleepPausing || _quitting)
            return;
        var now = DateTime.Now;
        try
        {
            if (SleepDue(player, now))
            {
                Log.Info("Таймер сна: пауза");
                try
                {
                    await player.PauseAsync();
                    await RestoreFadeAsync(player);
                }
                finally
                {
                    _sleepPausing = false;
                }
                return;
            }
            // Звук выключен: затихать нечему, а команда громкости включила бы его.
            if (player.State.Muted)
                return;
            var share = _settings?.Current is { SleepFade: true } fade ? _sleep.FadeShare(now, fade.SleepFadeSeconds) : 1;
            if (share >= 1)
            {
                await RestoreFadeAsync(player);
                return;
            }
            _fadeFrom ??= player.State.Volume;
            var volume = (int)Math.Round(_fadeFrom.Value * share);
            if (volume != player.State.Volume)
                await player.SetVolumeAsync(volume);
        }
        catch (Exception ex)
        {
            Log.Error("Таймер сна не поставил паузу", ex);
        }
    }

    private async Task RestoreFadeAsync(PlayerBridge player)
    {
        if (_fadeFrom is not { } volume)
            return;
        _fadeFrom = null;
        await player.SetVolumeAsync(volume, keepMuted: true);
    }

    private async void OnSettingsChanged(object? sender, AppSettings settings)
    {
        _hotkeys?.Apply(settings);
        VolumePopupWindow.WheelStep = HotkeyMap.VolumeStepOf(settings);
        if (settings.StartWithWindows != _autostartApplied)
        {
            _autostartApplied = settings.StartWithWindows;
            Autostart.Apply(_autostartApplied);
        }
        if (_player is not null)
        {
            await _player.SetAudioOnlyAsync(!settings.ShowVideo);
            await _player.SetGlassPageAsync(settings is { GlassWidgets: true, GlassPage: true });
            await _player.SetPageLavaAsync(PageLava.Wanted(settings), settings.PageLavaPercent);
            _pageLava?.Invalidate();
            await _player.SetPageButtonsAsync(settings.PageButtons);
            await _player.SetMiniOnTopAsync(settings.MiniOnTop);
        }
        _window?.SetMiniOnTop(settings.MiniOnTop);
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
        await EnterMiniAsync();
    }

    private async Task EnterMiniAsync()
    {
        _resumeMini = false;
        if (_window is null || _player is null || _taskbar is null)
            return;
        if (_taskbar.MiniScreenRect() is not { } aboveWidget)
        {
            Log.Warn("Мини-экран: виджет ещё не на панели задач");
            return;
        }
        // Туда, куда его перетащили в прошлый раз, если это место ещё на экране.
        var screens = System.Windows.Forms.Screen.AllScreens
            .Select(s => new PixelRect(s.WorkingArea.Left, s.WorkingArea.Top, s.WorkingArea.Width, s.WorkingArea.Height));
        var rect = MiniPlacement.Choose(_settings!.Current, aboveWidget, screens);
        // Страница не готова: без этого окно сжималось до 320×180 с целым сайтом внутри.
        var onTop = _settings.Current.MiniOnTop;
        await _player.SetMiniOnTopAsync(onTop);
        if (await _player.SetMiniAsync(true))
            _window.EnterMini(rect, onTop);
    }

    private async Task ToggleMiniOnTopAsync()
    {
        if (_settings is null || _window is null || _player is null)
            return;
        var onTop = !_settings.Current.MiniOnTop;
        _settings.SaveQuietly(s => s with { MiniOnTop = onTop });
        _window.SetMiniOnTop(onTop);
        await _player.SetMiniOnTopAsync(onTop);
    }

    // Кнопка в левом верхнем углу мини-экрана: забыть место и размер, вернуть на место по умолчанию.
    private void ResetMini()
    {
        _settings?.SaveQuietly(s => s with { MiniLeft = null, MiniTop = null, MiniWidth = null, MiniHeight = null });
        if (_taskbar?.MiniScreenRect() is { } rect)
            _window?.MoveMini(rect);
    }

    // Ctrl+Z: отменить последнее действие с песней (отметку или переключение), даже если песня уже не играет.
    private Task UndoAsync() => _player is null ? Task.CompletedTask : RunUndoAsync(_history.UndoLatest(_player.State));

    /// <summary>Отменить выбранное в окне истории действие.</summary>
    private Task UndoActionAsync(int id) =>
        _player is null ? Task.CompletedTask : RunUndoAsync(_history.Undo(id, _player.State));

    private async Task RunUndoAsync(UndoStep? step)
    {
        if (_player is not { } player || step is null)
            return;
        switch (step)
        {
            case ReplayStep replay:
                await player.PlayTrackAsync(replay.VideoId, replay.PlaylistId);
                break;
            // У играющей песни нажимаем кнопки сайта, чтобы они сразу показали новую отметку. Кроме дизлайка:
            // кнопка «Не нравится» переключает песню, поэтому его, как и отметки других песен, ставим запросом.
            case SetLikeStep { IsCurrent: true, Target: not LikeStatus.Dislike } like:
                var button = TrackHistory.ButtonFor(like.Target, player.State.Like);
                if (button is not null)
                    await (button == LikeButton.Like ? player.LikeAsync() : player.DislikeAsync());
                break;
            case SetLikeStep { ReturnToPlaylist: { } playlist } like:
                await player.ReturnWithLikeAsync(like.VideoId, like.Target, playlist, keepPause: !player.State.Playing);
                break;
            case SetLikeStep like:
                await player.SetLikeAsync(like.VideoId, like.Target);
                break;
        }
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

    private void ShowSettingsPage()
    {
        ShowMainWindow();
        _window?.OpenSettings();
    }

    private static void OpenDataFolder() =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataRoot}\"") { UseShellExecute = true });

    private void ToggleHistory()
    {
        if (_settings is not null)
            HistoryWindow.Toggle(_history, UndoActionAsync, _settings, _taskbar?.WidgetPlacement());
    }

    private void ToggleFlyout()
    {
        // Без песни плееру нечего показать: щелчок открывает окно, где можно войти или выбрать музыку.
        if (_player?.State is not { HasTrack: true })
        {
            ShowMainWindow();
            return;
        }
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

    // «Открыть YTM Bar» из трея, меню, всплывающего окна или второго запуска exe: из мини-экрана сначала выходим,
    // иначе окно молча не открывалось (аудит 31.10.2026).
    private async void ShowMainWindow()
    {
        // Страница одна на окно: мини-экран и обычное окно не могут быть видны вместе. Мини-экран уступает место
        // и возвращается, когда окно закроют.
        _resumeMini |= _window?.IsMini == true;
        await ExitMiniAsync();
        _window?.ShowFromTray();
    }

    private void ListenForShowRequests(EventWaitHandle showEvent)
    {
        var thread = new Thread(() =>
        {
            while (showEvent.WaitOne())
                Dispatcher.BeginInvoke(ShowMainWindow);
        })
        { IsBackground = true, Name = "ShowWindowListener" };
        thread.Start();
    }

    // Точная секунда на выходе и при выключении Windows, а не та, что была сохранена до 15 секунд назад.
    private void SaveExactSession()
    {
        if (!_restoreAsked || _player?.State is not { HasTrack: true, Restoring: false } state)
            return;
        var last = new LastSession(state.VideoId, state.PlaylistId, state.Position);
        if (last.IsValid)
            _settings?.SaveSession(last);
    }

    private static readonly TimeSpan ExitVolumeLimit = TimeSpan.FromSeconds(1);

    // Программа закрывается: таймер сна больше не трогает громкость, а упавший браузер не повод для перезапуска.
    private bool _quitting;

    private async void ExitApp()
    {
        if (_quitting)
            return;
        _quitting = true;
        SaveExactSession();
        // Выход посреди затихания: сайт запомнил бы убавленную громкость.
        if (_fadeFrom is not null && _player is { } player)
            await Task.WhenAny(RestoreFadeAsync(player), Task.Delay(ExitVolumeLimit));
        _hotkeys?.Dispose();
        _hotkeys = null;
        _sleepTick?.Stop();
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
        LogUnhandled(e.Exception);
        if (RenderRecovery.ShouldRestart(e.Exception, RestartedBefore, Uptime))
        {
            Log.Warn("Отрисовка окон сломалась (упал dwm или видеодрайвер): перезапускаю программу");
            e.Handled = true;
            RestartAfterFailure();
            return;
        }
        if (RenderRecovery.IsRenderMemoryFailure(e.Exception))
        {
            // Без окна с ошибкой: памяти не хватает всей Windows, чаще всего из-за игры, и окно выскочило бы поверх неё.
            e.Handled = true;
            if (_renderFailures.Hit(DateTime.UtcNow) && RenderRecovery.ShouldRestartAfterMemoryFailure(RestartedBefore, Uptime))
            {
                Log.Warn("Отрисовка окон сломалась (не хватило памяти): перезапускаю программу");
                RestartAfterFailure();
            }
            return;
        }
        // Окно одно за запуск: повторяющаяся ошибка открывала их стопкой, в том числе поверх игры (01.11.2026).
        if (!_errorShown)
        {
            _errorShown = true;
            MessageBox.Show($"Произошла ошибка, подробности в журнале:\n{AppPaths.LogFile}", "YTM Bar",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
        e.Handled = true;
    }

    // Одна и та же ошибка подряд пишется целиком один раз: 25.12.2026 111 одинаковых заняли больше тысячи строк.
    private void LogUnhandled(Exception error)
    {
        var text = error.ToString();
        if (text == _lastErrorText)
        {
            Log.Error($"Необработанная ошибка повторилась: {error.GetType().Name}");
            return;
        }
        _lastErrorText = text;
        Log.Error("Необработанная ошибка", error);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _showEvent?.Dispose();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }
}
