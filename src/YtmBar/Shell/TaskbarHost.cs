using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Shell;

/// <summary>
/// Раз в секунду расставляет виджет и полоски по свободным местам панели задач и подстраивает цвета под светлую
/// или тёмную тему. Сами кнопки панели перечитывает, только когда она изменилась: см. <see cref="TaskbarWalkSchedule"/>.
/// </summary>
public sealed class TaskbarHost
{
    // Чтобы видео внутри рамки было 16:9: см. MiniPlacement.KeepAspect.
    private const double MiniWidthDip = 328;
    private const double MiniHeightDip = 190;
    private const double MiniGapDip = 6;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WalkCountPeriod = TimeSpan.FromHours(1);

    // Зазор между виджетом и блоком громкости.
    private const double GroupGapDip = 4;

    private readonly TaskbarParts _parts;
    private TaskbarWidget _widget;
    private TaskbarBars _bars;
    private TaskbarVolume _volume;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _timer;
    private PlayerState _state = PlayerState.Empty;
    private TaskbarSnapshot? _snapshot;
    private readonly TaskbarWalkSchedule _walkSchedule = new();
    private int _walkCount;
    private DateTime _walkCountSince = DateTime.UtcNow;
    private bool _probing;
    private bool _tickAgain;
    private bool? _lightTheme;
    private AppSettings? _lookFor;

    /// <summary>Самый заметный цвет обложки, «RRGGBB»; без обложки пусто.</summary>
    public string AccentHex => _coverColors.Count > 0 ? _coverColors[0].ToHex() : "";
    private AudioSpectrum? _audio;
    private PlayerBridge? _player;
    private Span? _groupSpan;
    private Span? _barsSpan;
    private Func<double> _maxBarsWidth = () => Tuning.BarsWidthMax;

    /// <summary>Самый широкий визуализатор, которому сейчас есть место на панели (точки); для ползунка ширины.</summary>
    public double MaxBarsWidthDip => Math.Max(Tuning.BarsWidthMin, _maxBarsWidth());
    private (BarsPlacement, int)? _barsKey;
    private DateTime? _trayOverBarsSince;
    private int _trayOverBarsCount;
    private int? _trayLeft;
    private DateTime _trayChangedAt = DateTime.UtcNow;
    private string _lastProblem = "";
    private IReadOnlyList<Rgb> _coverColors = [];
    private BlockLook? _look;
    private (BlockTheme, Color, IReadOnlyList<Rgb>) _lookKey;

    public TaskbarHost(TaskbarParts parts, SettingsService settings)
    {
        _parts = parts;
        _settings = settings;
        (_widget, _bars, _volume) = CreateWindows();
        _timer = new DispatcherTimer { Interval = Interval };
        _timer.Tick += async (_, _) => await TickSafelyAsync();
        settings.Changed += async (_, _) => await TickSafelyAsync();
    }

    public void Start()
    {
        _timer.Start();
        _ = TickSafelyAsync();
    }

    private (TaskbarWidget, TaskbarBars, TaskbarVolume) CreateWindows()
    {
        var widget = _parts.Widget();
        var bars = _parts.Bars();
        var volume = _parts.Volume();
        widget.CoverColorsChanged += colors =>
        {
            _coverColors = CoverTint.Next(_coverColors, colors, widget.CoverIsMonochrome, _state.Mini);
            bars.SetCoverColors(CoverColors.ForBars(_coverColors));
            if (_player is { } player)
                _ = player.SetAccentAsync(AccentHex);
            ApplyTint();
        };
        widget.EnsureCreated();
        bars.EnsureCreated();
        volume.EnsureCreated();
        return (widget, bars, volume);
    }

    // Окна встроены в панель задач и гибнут вместе с ней, когда Проводник перезапускается (запись 30.10.2026:
    // после перезапуска каждую секунду «SetParent не сработал, код 1400»). Тогда они создаются заново.
    private void RecreateIfDestroyed()
    {
        if (!_widget.IsDestroyed && !_bars.IsDestroyed && !_volume.IsDestroyed)
            return;
        Log.Info("Окна на панели задач уничтожены (перезапуск Проводника) — создаю заново");
        foreach (var window in new TaskbarChildWindow[] { _widget, _bars, _volume })
            window.CloseQuietly();
        (_widget, _bars, _volume) = CreateWindows();
        _groupSpan = null;
        _barsSpan = null;
        _barsKey = null;
        _lookFor = null;
        _bars.Audio = _audio;
        if (_player is { } player)
        {
            _widget.Attach(player);
            _volume.Attach(player);
        }
        OnState(_state);
    }

    public void Attach(PlayerBridge player)
    {
        _player = player;
        _widget.Attach(player);
        _volume.Attach(player);
        player.StateChanged += (_, state) => OnState(state);
        OnState(player.State);
    }

    public void Close()
    {
        _timer.Stop();
        LavaSurface.Widget.Running = false;
        _audio?.Dispose();
        _widget.Close();
        _bars.Close();
        _volume.Close();
    }

    /// <summary>Где блок громкости (пиксели экрана) и рабочая область монитора — для ползунка над ним.</summary>
    internal (PixelRect Block, PixelRect WorkArea)? VolumePlacement()
    {
        if (_snapshot is not { } snap || _volume.ScreenSpan is not { } span)
            return null;
        var area = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(span.Left, snap.Bounds.Top)).WorkingArea;
        return (new PixelRect(span.Left, snap.Bounds.Top, span.Width, snap.Height),
            new PixelRect(area.Left, area.Top, area.Width, area.Height));
    }

    /// <summary>Где сейчас виджет (пиксели экрана) и рабочая область его монитора.</summary>
    internal (PixelRect Widget, PixelRect WorkArea)? WidgetPlacement()
    {
        if (_snapshot is not { } snap || _widget.ScreenSpan is not { } span)
            return null;
        var widget = new PixelRect(span.Left, snap.Bounds.Top, span.Width, snap.Height);
        var area = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(span.Left, snap.Bounds.Top)).WorkingArea;
        return (widget, new PixelRect(area.Left, area.Top, area.Width, area.Height));
    }

    /// <summary>Где поставить мини-экран клипа: у левого края над панелью (просьба владельца 01.11.2026), в экранных пикселях.</summary>
    internal PixelRect? MiniScreenRect()
    {
        if (_snapshot is not { } snap)
            return null;
        var w = (int)(MiniWidthDip * snap.Scale);
        var h = (int)(MiniHeightDip * snap.Scale);
        var gap = (int)(MiniGapDip * snap.Scale);
        return new PixelRect(snap.Bounds.Left + gap, snap.Bounds.Top - h - gap, w, h);
    }

    public void ShowReaction(LikeStatus status) => _bars.ShowReaction(status);

    internal System.Windows.FrameworkElement BarsPreview(BarsMode mode) => _bars.CreatePreview(mode);

    /// <summary>Вид блоков сейчас: для рисунков в настройках. Пока вид не применён — null.</summary>
    internal BlockLook? CurrentLook => _look;

    internal bool WidgetCompact => _widget.IsCompact;

    private void OnState(PlayerState state)
    {
        var hadTrack = _state.HasTrack;
        var wasPlaying = _state.Playing;
        _state = state;
        if (state.Playing != wasPlaying)
            LavaSurface.Widget.Running = LavaMoves(_lookFor);
        _widget.Apply(state);
        _bars.Playing = state.Playing;
        if (state.HasTrack != hadTrack)
            _ = TickSafelyAsync();
    }

    // Любая ошибка пишется в журнал один раз и не показывает окно ошибки.
    private async Task TickSafelyAsync()
    {
        try
        {
            await TickAsync();
        }
        catch (Exception ex)
        {
            Problem($"Ошибка виджета: {ex}");
        }
    }

    private async Task TickAsync()
    {
        // Щелчок по полоскам во время обхода панели не теряется: после обхода раскладка делается ещё раз
        // (запись 30.10.2026: при быстрых щелчках развёрнутые полоски оставались шириной свёрнутой кнопки).
        if (_probing)
        {
            _tickAgain = true;
            return;
        }
        if (_widget.Hwnd == IntPtr.Zero)
            return;
        _probing = true;
        try
        {
            RecreateIfDestroyed();
            ApplyLook();
            // Блоки видны и без песни: виджет — часть программы, а не только плеера. Раньше без песни они прятались,
            // и при первом запуске, без входа или без сети панель оставалась пустой (01.11.2026).
            if (TaskbarProbe.ReadShape() is not { } shape)
            {
                TaskbarMissing();
                return;
            }
            // Панель не менялась: прежний снимок верен, а раскладка для настроек и трея обхода не требует.
            var snapshot = _snapshot;
            if (_walkSchedule.ShouldWalk(shape, DateTime.UtcNow) || snapshot is null)
            {
                snapshot = await Task.Run(() => TaskbarProbe.Take(Environment.ProcessId));
                CountWalk();
                if (snapshot is null)
                {
                    TaskbarMissing();
                    return;
                }
                // Открыт «Пуск» (или поиск, виджеты): кнопки панели в снимке на неверных местах — ничего не двигаем.
                if (snapshot.ShellFlyoutOpen)
                    return;
                _walkSchedule.Walked(DateTime.UtcNow);
                _snapshot = snapshot;
            }
            // Те же настройки, по которым выбран вид: иначе вид и ширина могли взяться из разных щелчков.
            Layout(snapshot, _lookFor ?? _settings.Current);
        }
        // UIA бросает ElementNotAvailableException и COMException, когда Проводник перезапускается
        // или панель перестраивается прямо во время обхода.
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ElementNotAvailableException)
        {
            // С видом и кодом: у ошибок UI Automation текст бывает пустым (15 таких строк к 29.12.2026).
            Problem($"Ошибка размещения виджета: {ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message}");
        }
        finally
        {
            _probing = false;
            if (_tickAgain)
            {
                _tickAgain = false;
                _ = TickSafelyAsync();
            }
        }
    }

    private void TaskbarMissing()
    {
        Problem("Панель задач не найдена");
        HideAll();
    }

    // Сколько обходов на деле, по журналу: от этого зависит рост памяти в Проводнике.
    private void CountWalk()
    {
        _walkCount++;
        if (DateTime.UtcNow - _walkCountSince < WalkCountPeriod)
            return;
        Log.Info($"Обходов панели за час: {_walkCount}, трей заходил на полоски: {_trayOverBarsCount}");
        _walkCount = 0;
        _trayOverBarsCount = 0;
        _walkCountSince = DateTime.UtcNow;
    }

    private void Layout(TaskbarSnapshot snapshot, AppSettings settings)
    {
        if (!_widget.EnsureParent(snapshot.Handle) || !_bars.EnsureParent(snapshot.Handle) || !_volume.EnsureParent(snapshot.Handle))
            return;
        var frame = new Span(snapshot.Bounds.Left, snapshot.Bounds.Right);
        var scale = snapshot.Scale;

        // Виджет и блок громкости ищут место вместе: громкость встаёт справа от виджета (у «Пуска»).
        var withVolume = settings.ShowVolumeBlock;
        var extra = withVolume ? (int)((TaskbarVolume.WidthDip + GroupGapDip) * scale) : 0;
        var groupSlot = TaskbarLayout.FindSlot(frame, snapshot.Occupied, snapshot.TrayLeft,
            (int)(TaskbarWidget.PreferredWidthDip * scale) + extra, (int)(TaskbarWidget.MinWidthDip * scale) + extra,
            _groupSpan);
        // Переезд виджета пишется в журнал вместе с тем, что видно на панели: так находятся случаи вроде «Пуска».
        if (_groupSpan is { } was && groupSlot is { } now && (now.Left != was.Left || now.Right != was.Right))
            Log.Info($"Виджет переехал {was.Left}–{was.Right} → {now.Left}–{now.Right}; трей {snapshot.TrayLeft}, " +
                     $"занято: {string.Join(" ", snapshot.Occupied.OrderBy(o => o.Left).Select(o => $"{o.Left}-{o.Right}"))}");
        _groupSpan = groupSlot;
        if (groupSlot is { } group)
        {
            var (ws, vs) = withVolume
                ? TaskbarLayout.SplitGroup(group, (int)(TaskbarVolume.WidthDip * scale), (int)(GroupGapDip * scale))
                : (group, default);
            _widget.SetWidthDip(ws.Width / scale);
            _widget.PlaceAt(snapshot, ws);
            if (withVolume)
                _volume.PlaceAt(snapshot, vs);
            else
                _volume.HideChild();
            _lastProblem = "";
        }
        else
        {
            Problem("На панели задач нет свободного места для виджета");
            _widget.HideChild();
            _volume.HideChild();
        }

        // «Рядом с виджетом» для полосок — после всей группы. Полоски тоже «липкие»: остаются на месте, пока оно свободно
        // и не поменялись их настройки (ширина, место).
        var wantedBars = (int)(TaskbarBars.WidthDip(settings) * scale);
        var barsKey = (settings.BarsPlacement, wantedBars);
        var occupiedWithGroup = groupSlot is { } g ? snapshot.Occupied.Append(g).ToList() : snapshot.Occupied.ToList();
        var occupied = snapshot.Occupied.ToList();
        var minBars = (int)(Math.Min(Tuning.BarsWidthMin, TaskbarBars.WidthDip(settings)) * scale);
        // Тесно: блок ужимается до места, что есть, но не уже Tuning.BarsWidthMin. Ползунок ширины берёт предел отсюда же.
        var barsWidth = TaskbarLayout.FitBarsWidth(frame, occupied, snapshot.TrayLeft, groupSlot, wantedBars, minBars, settings.BarsPlacement)
            ?? wantedBars;
        _maxBarsWidth = () => (TaskbarLayout.FitBarsWidth(frame, occupied, snapshot.TrayLeft, groupSlot,
            (int)(Tuning.BarsWidthMax * scale), (int)(Tuning.BarsWidthMin * scale), settings.BarsPlacement) ?? 0) / scale;
        var fresh = TaskbarLayout.FindBarsSlot(frame, snapshot.Occupied, snapshot.TrayLeft, groupSlot, barsWidth, settings.BarsPlacement);
        var previous = _barsKey == barsKey ? _barsSpan : null;
        var barsSlot = TaskbarLayout.KeepOrMoveBars(previous,
            previous is { } prev && TaskbarLayout.StillFree(prev, frame, occupiedWithGroup), fresh, snapshot.TrayLeft,
            TrayOverBarsFor(previous, snapshot.TrayLeft), TrayCalmFor(snapshot.TrayLeft));
        if (_barsSpan is { } barsWas && barsSlot is { } barsNow && barsKey == _barsKey && barsNow != barsWas)
            // Без снимка панели: полоски ездят за треем, когда раскрывают «^», и полный снимок заполнял журнал
            // (31.10.2026: 217 строк из 763). Снимок остаётся у переездов виджета.
            Log.Info($"Полоски переехали {barsWas.Left}–{barsWas.Right} → {barsNow.Left}–{barsNow.Right}; трей {snapshot.TrayLeft}");
        _barsSpan = barsSlot;
        _barsKey = barsKey;
        if (barsSlot is { } bs)
            _bars.PlaceAt(snapshot, bs);
        else
            _bars.HideChild();
    }

    private TimeSpan TrayCalmFor(int trayLeft)
    {
        if (_trayLeft != trayLeft)
        {
            _trayLeft = trayLeft;
            _trayChangedAt = DateTime.UtcNow;
        }
        return DateTime.UtcNow - _trayChangedAt;
    }

    private TimeSpan TrayOverBarsFor(Span? bars, int trayLeft)
    {
        if (bars is not { } b || !TaskbarLayout.RanIntoTray(b, trayLeft))
        {
            _trayOverBarsSince = null;
            return TimeSpan.Zero;
        }
        if (_trayOverBarsSince is null)
        {
            _trayOverBarsSince = DateTime.UtcNow;
            // Не строкой на каждый раз: к 29.12.2026 такие строки занимали две трети журнала и вытесняли ошибки из архива.
            _trayOverBarsCount++;
        }
        return DateTime.UtcNow - _trayOverBarsSince.Value;
    }

    private void HideAll()
    {
        _widget.HideChild();
        _bars.HideChild();
        _volume.HideChild();
    }

    private void ApplyLook()
    {
        var light = SystemTheme.IsTaskbarLight();
        var settings = _settings.Current;
        // Позиция песни сохраняется раз в 15 с: на вид она не влияет, а кисти и ресурсы окна пересоздавались бы.
        if (_lightTheme == light && _lookFor is { } shown && shown with { LastSession = null, LastMuted = false } == settings with { LastSession = null, LastMuted = false })
            return;
        _lightTheme = light;
        _lookFor = settings;
        var ink = light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
        _widget.ApplyInk(ink);
        _widget.ApplyButtons(WidgetButtons.Parse(settings.WidgetButtons));
        ApplyBlocks(settings, ink);
        UpdateAudio(settings);
    }

    private void ApplyBlocks(AppSettings settings, Color ink)
    {
        // Настройки меняются и без отношения к виду: позиция песни сохраняется в них раз в 15 с. Вид создаётся заново только
        // при настоящей смене, иначе цвет прыгал бы при каждом сохранении.
        var theme = BlockTheme.From(settings);
        var key = (theme, ink, _coverColors);
        if (_look is null || key != _lookKey)
        {
            _look = BlockLook.Create(theme, _coverColors, ink);
            _lookKey = key;
        }
        // Цвета и скорость лавы на вид блоков не влияют: лампа одна, её картинка просто меняется.
        var lava = LavaSurface.Widget;
        lava.Speed = LavaPalettes.Speed(settings);
        lava.SetColors(LavaPalettes.For(settings, _coverColors));
        lava.Running = LavaMoves(settings);
        var look = _look;
        _widget.ApplyBlockLook(look);
        _bars.ApplyLook(settings, ink, look);
        _volume.ApplyLook(ink, look);
    }

    // Лава движется под стеклом, пока играет музыка; на паузе стоит (или выключена совсем).
    private bool LavaMoves(AppSettings? settings) =>
        settings is not null && _state.Playing && BlockTheme.From(settings) is { Motion: true } theme
        && BlockLook.LavaOpacity(theme.Lava) is not null;

    // Новая обложка: блоки меняют оттенок. Пока вид не применён ни разу, это сделает ближайший ApplyLook.
    private void ApplyTint()
    {
        if (_lookFor is { } settings && _lightTheme is { } light)
            ApplyBlocks(settings, light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White);
    }

    // Захват звука работает, только пока полоски видны и включена реакция на звук.
    private void UpdateAudio(AppSettings settings)
    {
        var wanted = !settings.BarsCollapsed && settings.BarsPlacement != BarsPlacement.Hidden;
        if (wanted && _audio is null)
        {
            _audio = new AudioSpectrum(() => _player?.BrowserProcessId);
            _bars.Audio = _audio;
        }
        else if (!wanted && _audio is not null)
        {
            _bars.Audio = null;
            _audio.Dispose();
            _audio = null;
        }
    }

    // Одна и та же проблема пишется в журнал один раз, а не каждую секунду.
    private void Problem(string message)
    {
        if (message == _lastProblem)
            return;
        _lastProblem = message;
        Log.Warn(message);
    }
}

/// <summary>Как создать окна на панели задач: при старте и заново после перезапуска Проводника.</summary>
public sealed record TaskbarParts(Func<TaskbarWidget> Widget, Func<TaskbarBars> Bars, Func<TaskbarVolume> Volume);
