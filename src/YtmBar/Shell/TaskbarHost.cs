using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Threading;
using YtmBar.Core;
using YtmBar.Player;

namespace YtmBar.Shell;

/// <summary>
/// Раз в секунду смотрит на панель задач и расставляет виджет и полоски по свободным местам,
/// подстраивает цвета под светлую или тёмную тему.
/// </summary>
public sealed class TaskbarHost
{
    // Запас под сдвиг значков по центру панели (полкнопки), см. TaskbarLayout.FindSlot.
    private const double IconShiftReserveDip = 24;
    private const double MiniWidthDip = 320;
    private const double MiniHeightDip = 180;
    private const double MiniGapDip = 8;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly TaskbarWidget _widget;
    private readonly TaskbarBars _bars;
    private readonly SettingsService _settings;
    private readonly DispatcherTimer _timer;
    private PlayerState _state = PlayerState.Empty;
    private TaskbarSnapshot? _snapshot;
    private bool _probing;
    private bool? _lightTheme;
    private AppSettings? _lookFor;
    private AudioSpectrum? _audio;
    private PlayerBridge? _player;
    private string _lastProblem = "";

    public TaskbarHost(TaskbarWidget widget, TaskbarBars bars, SettingsService settings)
    {
        _widget = widget;
        _bars = bars;
        _settings = settings;
        _timer = new DispatcherTimer { Interval = Interval };
        _timer.Tick += async (_, _) => await TickSafelyAsync();
        settings.Changed += async (_, _) => await TickSafelyAsync();
    }

    public void Start()
    {
        _widget.EnsureCreated();
        _bars.EnsureCreated();
        _timer.Start();
        _ = TickSafelyAsync();
    }

    public void Attach(PlayerBridge player)
    {
        _player = player;
        _widget.Attach(player);
        player.StateChanged += (_, state) => OnState(state);
        OnState(player.State);
    }

    public void Close()
    {
        _timer.Stop();
        _audio?.Dispose();
        _widget.Close();
        _bars.Close();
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

    /// <summary>Где поставить мини-экран клипа: над виджетом, в экранных пикселях.</summary>
    internal PixelRect? MiniScreenRect()
    {
        if (_snapshot is not { } snap || _widget.ScreenSpan is not { } span)
            return null;
        var w = (int)(MiniWidthDip * snap.Scale);
        var h = (int)(MiniHeightDip * snap.Scale);
        var center = (span.Left + span.Right) / 2;
        var left = Math.Clamp(center - w / 2, snap.Bounds.Left, snap.Bounds.Right - w);
        var top = snap.Bounds.Top - h - (int)(MiniGapDip * snap.Scale);
        return new PixelRect(left, top, w, h);
    }

    private void OnState(PlayerState state)
    {
        var hadTrack = _state.HasTrack;
        _state = state;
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
        if (_probing || _widget.Hwnd == IntPtr.Zero)
            return;
        _probing = true;
        try
        {
            ApplyLook();
            if (!_state.HasTrack)
            {
                HideAll();
                return;
            }
            var snapshot = await Task.Run(() => TaskbarProbe.Take(Environment.ProcessId));
            if (snapshot is null)
            {
                Problem("Панель задач не найдена");
                HideAll();
                return;
            }
            _snapshot = snapshot;
            Layout(snapshot);
        }
        // UIA бросает ElementNotAvailableException и COMException, когда Проводник перезапускается
        // или панель перестраивается прямо во время обхода.
        catch (Exception ex) when (ex is COMException or InvalidOperationException or ElementNotAvailableException)
        {
            Problem($"Ошибка размещения виджета: {ex.Message}");
        }
        finally
        {
            _probing = false;
        }
    }

    private void Layout(TaskbarSnapshot snapshot)
    {
        if (!_widget.EnsureParent(snapshot.Handle) || !_bars.EnsureParent(snapshot.Handle))
            return;
        var frame = new Span(snapshot.Bounds.Left, snapshot.Bounds.Right);
        var scale = snapshot.Scale;

        var widgetSlot = TaskbarLayout.FindSlot(frame, snapshot.Occupied, snapshot.TrayLeft,
            (int)(TaskbarWidget.PreferredWidthDip * scale), (int)(TaskbarWidget.MinWidthDip * scale),
            (int)(IconShiftReserveDip * scale));
        if (widgetSlot is { } ws)
        {
            _widget.SetWidthDip(ws.Width / scale);
            _widget.PlaceAt(snapshot, ws);
            _lastProblem = "";
        }
        else
        {
            Problem("На панели задач нет свободного места для виджета");
            _widget.HideChild();
        }

        var barsSlot = TaskbarLayout.FindBarsSlot(frame, snapshot.Occupied, snapshot.TrayLeft, widgetSlot,
            (int)(TaskbarBars.WidthDip(_settings.Current.BarsWidth) * scale), _settings.Current.BarsPlacement);
        if (barsSlot is { } bs)
            _bars.PlaceAt(snapshot, bs);
        else
            _bars.HideChild();
    }

    private void HideAll()
    {
        _widget.HideChild();
        _bars.HideChild();
    }

    private void ApplyLook()
    {
        var light = SystemTheme.IsTaskbarLight();
        var settings = _settings.Current;
        if (_lightTheme == light && _lookFor == settings)
            return;
        _lightTheme = light;
        _lookFor = settings;
        var ink = light ? Color.FromRgb(0x1A, 0x1A, 0x1A) : Colors.White;
        _widget.ApplyInk(ink);
        _bars.ApplyLook(settings, ink, _widget.BlockBrush);
        UpdateAudio(settings);
    }

    // Захват звука работает, только пока полоски видны и включена реакция на звук.
    private void UpdateAudio(AppSettings settings)
    {
        var wanted = settings.BarsReactToSound && settings.BarsPlacement != BarsPlacement.Hidden;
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
