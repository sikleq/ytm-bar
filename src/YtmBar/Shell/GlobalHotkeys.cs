using System.Runtime.InteropServices;
using System.Windows.Interop;
using YtmBar.Core;

namespace YtmBar.Shell;

/// <summary>
/// Сочетания клавиш на всю систему: работают, когда окно программы закрыто или впереди другая программа.
/// Регистрируются на невидимом окне-приёмнике сообщений.
/// </summary>
internal sealed class GlobalHotkeys : IDisposable
{
    private readonly HwndSource _source;
    private readonly List<HotkeyAction> _registered = [];
    private readonly HashSet<HotkeyAction> _busy = [];

    /// <summary>Сочетание действия не зарегистрировалось: его уже заняла другая программа.</summary>
    public bool IsBusy(HotkeyAction action) => _busy.Contains(action);
    private AppSettings? _settings;
    private bool _suspended;

    public event Action<HotkeyAction>? Pressed;

    public GlobalHotkeys()
    {
        _source = new HwndSource(new HwndSourceParameters("YtmBar.Hotkeys") { ParentWindow = Native.HwndMessage, WindowStyle = 0 });
        _source.AddHook(OnMessage);
    }

    public void Apply(AppSettings settings)
    {
        _settings = settings;
        Register();
    }

    /// <summary>Пока в настройках ловят новое сочетание, старые не срабатывают: иначе нажатие ушло бы плееру.</summary>
    public bool Suspended
    {
        set
        {
            if (_suspended == value)
                return;
            _suspended = value;
            Register();
        }
    }

    private void Register()
    {
        Unregister();
        if (_suspended || _settings is null)
            return;
        _busy.Clear();
        foreach (var (action, hotkey) in HotkeyMap.Active(_settings))
        {
            const uint noRepeat = 0x4000;
            var repeat = HotkeyMap.Repeats(action);
            var modifiers = (uint)hotkey.Modifiers | (repeat ? 0 : noRepeat);
            if (Native.RegisterHotKey(_source.Handle, (int)action, modifiers, (uint)hotkey.Key))
            {
                _registered.Add(action);
                continue;
            }
            _busy.Add(action);
            Log.Info($"Сочетание {hotkey.Format()} занято другой программой (код {Marshal.GetLastPInvokeError()}), не работает");
        }
    }

    private void Unregister()
    {
        foreach (var action in _registered)
            Native.UnregisterHotKey(_source.Handle, (int)action);
        _registered.Clear();
    }

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Native.WmHotkey && Enum.IsDefined((HotkeyAction)(int)wParam))
        {
            handled = true;
            Pressed?.Invoke((HotkeyAction)(int)wParam);
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Unregister();
        _source.Dispose();
    }
}
