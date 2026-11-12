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

/// <summary>Что делает сочетание клавиш. Номера не менять: это id сочетания в Windows.</summary>
public enum HotkeyAction
{
    PlayPause,
    Next,
    Previous,
    VolumeUp,
    VolumeDown,
    Mute,
    SeekForward,
    SeekBack,
    Shuffle,
    Repeat,
    Like,
    Dislike,
    ShowWindow,
    ToggleFlyout,
    ToggleMini,
    SleepTimer,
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
    /// <summary>На сколько делений (из 100) меняет громкость одно нажатие, если не задано своё.</summary>
    public const int VolumeStep = 5;

    public const int VolumeStepMin = 1;
    public const int VolumeStepMax = 20;
    public const int SeekStepMin = 5;
    public const int SeekStepMax = 60;

    public const string Music = "Музыка";
    public const string Volume = "Громкость";
    public const string Marks = "Отметки";
    public const string Windows = "Окна и таймер";

    /// <summary>Все действия по группам, в порядке вкладки настроек.</summary>
    public static readonly IReadOnlyList<(HotkeyAction Action, string Text, string Group)> Actions =
    [
        (HotkeyAction.PlayPause, "Играть или пауза", Music),
        (HotkeyAction.Next, "Следующая песня", Music),
        (HotkeyAction.Previous, "Предыдущая песня", Music),
        (HotkeyAction.SeekForward, "Перемотать вперёд", Music),
        (HotkeyAction.SeekBack, "Перемотать назад", Music),
        (HotkeyAction.Shuffle, "Перемешать", Music),
        (HotkeyAction.Repeat, "Повтор", Music),
        (HotkeyAction.VolumeUp, "Громче", Volume),
        (HotkeyAction.VolumeDown, "Тише", Volume),
        (HotkeyAction.Mute, "Выключить или включить звук", Volume),
        (HotkeyAction.Like, "Нравится", Marks),
        (HotkeyAction.Dislike, "Не нравится", Marks),
        (HotkeyAction.ShowWindow, "Открыть окно программы", Windows),
        (HotkeyAction.ToggleFlyout, "Всплывающий плеер", Windows),
        (HotkeyAction.ToggleMini, "Мини-экран клипа", Windows),
        (HotkeyAction.SleepTimer, "Таймер сна: включить или выключить", Windows),
    ];

    public static string Text(HotkeyAction action) => Actions.First(a => a.Action == action).Text;

    /// <summary>Повтор при удержании: громкость и перемотку удобно держать, а песни перелистывались бы пачкой.</summary>
    public static bool Repeats(HotkeyAction action) =>
        action is HotkeyAction.VolumeUp or HotkeyAction.VolumeDown or HotkeyAction.SeekForward or HotkeyAction.SeekBack;

    public static string Get(AppSettings settings, HotkeyAction action) => action switch
    {
        HotkeyAction.PlayPause => settings.HotkeyPlayPause,
        HotkeyAction.Next => settings.HotkeyNext,
        HotkeyAction.Previous => settings.HotkeyPrevious,
        HotkeyAction.VolumeUp => settings.HotkeyVolumeUp,
        HotkeyAction.VolumeDown => settings.HotkeyVolumeDown,
        _ => More(settings.HotkeysMore).GetValueOrDefault(action, ""),
    };

    // «Mute=Ctrl+Alt+M;Like=Ctrl+Alt+L»: непонятные части пропускаются.
    private static Dictionary<HotkeyAction, string> More(string text)
    {
        var map = new Dictionary<HotkeyAction, string>();
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var eq = part.IndexOf('=');
            if (eq > 0 && Enum.TryParse<HotkeyAction>(part[..eq], out var action) && Enum.IsDefined(action)
                && Hotkey.Parse(part[(eq + 1)..]) is { } hotkey)
                map[action] = hotkey.Format();
        }
        return map;
    }

    private static AppSettings With(AppSettings settings, HotkeyAction action, string value)
    {
        switch (action)
        {
            case HotkeyAction.PlayPause: return settings with { HotkeyPlayPause = value };
            case HotkeyAction.Next: return settings with { HotkeyNext = value };
            case HotkeyAction.Previous: return settings with { HotkeyPrevious = value };
            case HotkeyAction.VolumeUp: return settings with { HotkeyVolumeUp = value };
            case HotkeyAction.VolumeDown: return settings with { HotkeyVolumeDown = value };
        }
        var more = More(settings.HotkeysMore);
        if (value.Length == 0)
            more.Remove(action);
        else
            more[action] = value;
        return settings with
        {
            HotkeysMore = string.Join(";", Actions.Where(a => more.ContainsKey(a.Action)).Select(a => $"{a.Action}={more[a.Action]}")),
        };
    }

    /// <summary>
    /// Назначить действию сочетание (пустая строка — убрать). У другого действия такое же сочетание снимается:
    /// Windows отдаёт одно сочетание только одному действию.
    /// </summary>
    public static AppSettings Set(AppSettings settings, HotkeyAction action, string value)
    {
        var hotkey = Hotkey.Parse(value);
        if (hotkey is { } taken)
        {
            foreach (var (other, _, _) in Actions)
            {
                if (other != action && Hotkey.Parse(Get(settings, other)) == taken)
                    settings = With(settings, other, "");
            }
        }
        return With(settings, action, hotkey?.Format() ?? "");
    }

    /// <summary>Все сочетания как после установки, шаги громкости и перемотки тоже.</summary>
    public static AppSettings Reset(AppSettings settings)
    {
        var fresh = new AppSettings();
        return settings with
        {
            HotkeyPlayPause = fresh.HotkeyPlayPause,
            HotkeyNext = fresh.HotkeyNext,
            HotkeyPrevious = fresh.HotkeyPrevious,
            HotkeyVolumeUp = fresh.HotkeyVolumeUp,
            HotkeyVolumeDown = fresh.HotkeyVolumeDown,
            HotkeysMore = fresh.HotkeysMore,
            HotkeyVolumeStep = fresh.HotkeyVolumeStep,
            HotkeySeekStep = fresh.HotkeySeekStep,
        };
    }

    /// <summary>Шаг громкости из настроек, в пределах 1–20.</summary>
    public static int VolumeStepOf(AppSettings settings) => Math.Clamp(settings.HotkeyVolumeStep, VolumeStepMin, VolumeStepMax);

    /// <summary>Шаг перемотки из настроек, секунд, в пределах 5–60.</summary>
    public static int SeekStepOf(AppSettings settings) => Math.Clamp(settings.HotkeySeekStep, SeekStepMin, SeekStepMax);

    /// <summary>Что регистрировать: выключено — ничего; непонятные сочетания и повторы пропускаются.</summary>
    public static IReadOnlyList<(HotkeyAction Action, Hotkey Hotkey)> Active(AppSettings settings)
    {
        var active = new List<(HotkeyAction, Hotkey)>();
        if (!settings.HotkeysEnabled)
            return active;
        foreach (var (action, _, _) in Actions)
        {
            if (Hotkey.Parse(Get(settings, action)) is { } hotkey && active.All(a => a.Item2 != hotkey))
                active.Add((action, hotkey));
        }
        return active;
    }
}
