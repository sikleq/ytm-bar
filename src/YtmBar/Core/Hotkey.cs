namespace YtmBar.Core;

/// <summary>Клавиши-модификаторы; значения совпадают с MOD_* для RegisterHotKey.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Ctrl = 2,
    Shift = 4,
    Win = 8,
}

/// <summary>Что делает сочетание клавиш.</summary>
public enum HotkeyAction
{
    PlayPause,
    Next,
    Previous,
    VolumeUp,
    VolumeDown,
}

/// <summary>Сочетание клавиш на всю систему: модификаторы и код клавиши Windows (virtual key).</summary>
public readonly record struct Hotkey(HotkeyModifiers Modifiers, int Key)
{
    private const int VkF1 = 0x70;
    private const int VkF24 = 0x87;

    private static readonly (string Name, int Key)[] Named =
    [
        ("Space", 0x20), ("PageUp", 0x21), ("PageDown", 0x22), ("End", 0x23), ("Home", 0x24),
        ("Left", 0x25), ("Up", 0x26), ("Right", 0x27), ("Down", 0x28), ("Insert", 0x2D), ("Delete", 0x2E),
        ("Num0", 0x60), ("Num1", 0x61), ("Num2", 0x62), ("Num3", 0x63), ("Num4", 0x64),
        ("Num5", 0x65), ("Num6", 0x66), ("Num7", 0x67), ("Num8", 0x68), ("Num9", 0x69),
        ("Num*", 0x6A), ("Num+", 0x6B), ("Num-", 0x6D), ("Num/", 0x6F),
        (";", 0xBA), ("=", 0xBB), (",", 0xBC), ("-", 0xBD), (".", 0xBE), ("/", 0xBF), ("`", 0xC0),
        ("[", 0xDB), ("\\", 0xDC), ("]", 0xDD), ("'", 0xDE),
    ];

    /// <summary>Название клавиши для показа и хранения; null — клавишу в сочетание взять нельзя.</summary>
    public static string? KeyName(int key)
    {
        if (key is >= '0' and <= '9' or >= 'A' and <= 'Z')
            return ((char)key).ToString();
        if (key is >= VkF1 and <= VkF24)
            return $"F{key - VkF1 + 1}";
        foreach (var (name, vk) in Named)
        {
            if (vk == key)
                return name;
        }
        return null;
    }

    private static int? KeyFromName(string name)
    {
        if (name.Length == 1 && char.ToUpperInvariant(name[0]) is var c && (c is >= '0' and <= '9' or >= 'A' and <= 'Z'))
            return c;
        if (name.Length is 2 or 3 && char.ToUpperInvariant(name[0]) == 'F' && int.TryParse(name.AsSpan(1), out var f) && f is >= 1 and <= 24)
            return VkF1 + f - 1;
        foreach (var (known, vk) in Named)
        {
            if (string.Equals(known, name, StringComparison.OrdinalIgnoreCase))
                return vk;
        }
        return null;
    }

    /// <summary>
    /// Сочетание годится: клавиша известна и есть Ctrl, Alt или Win. Одна клавиша или клавиша с Shift мешала бы печатать;
    /// исключение — F1…F24.
    /// </summary>
    public bool IsUsable =>
        KeyName(Key) is not null
        && ((Modifiers & (HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Win)) != 0 || Key is >= VkF1 and <= VkF24);

    /// <summary>Разобрать «Ctrl+Alt+Space»; пустая или непонятная строка — null (сочетания нет).</summary>
    public static Hotkey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;
        // «Ctrl+Num+» и «Ctrl+=»: клавиша — всё после последнего разделителя модификаторов.
        var modifiers = HotkeyModifiers.None;
        var rest = text.Trim();
        while (true)
        {
            var plus = rest.IndexOf('+');
            if (plus <= 0 || !Enum.TryParse<HotkeyModifiers>(rest[..plus].Trim(), ignoreCase: true, out var modifier)
                || modifier == HotkeyModifiers.None || int.TryParse(rest[..plus], out _))
                break;
            modifiers |= modifier;
            rest = rest[(plus + 1)..].Trim();
        }
        if (KeyFromName(rest) is not { } key)
            return null;
        var hotkey = new Hotkey(modifiers, key);
        return hotkey.IsUsable ? hotkey : null;
    }

    public string Format()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl))
            parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
            parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
            parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win))
            parts.Add("Win");
        parts.Add(KeyName(Key) ?? "?");
        return string.Join("+", parts);
    }
}

/// <summary>Сочетания из настроек: что регистрировать в Windows.</summary>
public static class HotkeyMap
{
    /// <summary>На сколько делений (из 100) меняет громкость одно нажатие.</summary>
    public const int VolumeStep = 5;

    public static readonly IReadOnlyList<(HotkeyAction Action, string Text)> Actions =
    [
        (HotkeyAction.PlayPause, "Играть или пауза"),
        (HotkeyAction.Next, "Следующая песня"),
        (HotkeyAction.Previous, "Предыдущая песня"),
        (HotkeyAction.VolumeUp, "Громче"),
        (HotkeyAction.VolumeDown, "Тише"),
    ];

    public static string Get(AppSettings settings, HotkeyAction action) => action switch
    {
        HotkeyAction.PlayPause => settings.HotkeyPlayPause,
        HotkeyAction.Next => settings.HotkeyNext,
        HotkeyAction.Previous => settings.HotkeyPrevious,
        HotkeyAction.VolumeUp => settings.HotkeyVolumeUp,
        HotkeyAction.VolumeDown => settings.HotkeyVolumeDown,
        _ => "",
    };

    private static AppSettings With(AppSettings settings, HotkeyAction action, string value) => action switch
    {
        HotkeyAction.PlayPause => settings with { HotkeyPlayPause = value },
        HotkeyAction.Next => settings with { HotkeyNext = value },
        HotkeyAction.Previous => settings with { HotkeyPrevious = value },
        HotkeyAction.VolumeUp => settings with { HotkeyVolumeUp = value },
        HotkeyAction.VolumeDown => settings with { HotkeyVolumeDown = value },
        _ => settings,
    };

    /// <summary>
    /// Назначить действию сочетание (пустая строка — убрать). У другого действия такое же сочетание снимается:
    /// Windows отдаёт одно сочетание только одному действию.
    /// </summary>
    public static AppSettings Set(AppSettings settings, HotkeyAction action, string value)
    {
        var hotkey = Hotkey.Parse(value);
        if (hotkey is { } taken)
        {
            foreach (var (other, _) in Actions)
            {
                if (other != action && Hotkey.Parse(Get(settings, other)) == taken)
                    settings = With(settings, other, "");
            }
        }
        return With(settings, action, hotkey?.Format() ?? "");
    }

    /// <summary>Что регистрировать: выключено — ничего; непонятные сочетания и повторы пропускаются.</summary>
    public static IReadOnlyList<(HotkeyAction Action, Hotkey Hotkey)> Active(AppSettings settings)
    {
        var active = new List<(HotkeyAction, Hotkey)>();
        if (!settings.HotkeysEnabled)
            return active;
        foreach (var (action, _) in Actions)
        {
            if (Hotkey.Parse(Get(settings, action)) is { } hotkey && active.All(a => a.Item2 != hotkey))
                active.Add((action, hotkey));
        }
        return active;
    }
}
