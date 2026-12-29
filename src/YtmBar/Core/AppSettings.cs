using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace YtmBar.Core;

public enum BarsPalette
{
    /// <summary>Цвет акцента Windows.</summary>
    Accent,
    /// <summary>Цвет текста панели задач.</summary>
    Mono,
    /// <summary>Яркие цвета обложки текущей песни, каждая полоска своим цветом.</summary>
    Cover,
    /// <summary>Свои цвета владельца (1–6), см. <see cref="AppSettings.BarsCustomColors"/>.</summary>
    Custom,
}

public enum BarsMode
{
    /// <summary>Столбики от середины.</summary>
    Bars,
    /// <summary>Столбики снизу с пиками, как эквалайзер.</summary>
    BarsBottom,
    /// <summary>Три плавные волны: низкие, средние и высокие частоты.</summary>
    Wave,
    /// <summary>Залитая кривая спектра.</summary>
    Spectrum,
    /// <summary>Индикатор из сегментов с пиком; с цветом «как текст панели» — зелёные, жёлтые, красные сверху.</summary>
    Led,
    /// <summary>Форма звука, как на экране осциллографа.</summary>
    Scope,
    /// <summary>Огни: столбики во всю высоту, громкость — это яркость.</summary>
    Glow,
    /// <summary>Искры взлетают с полос и гаснут.</summary>
    Sparks,
    /// <summary>Лавовая лампа во весь блок (<see cref="LavaSim"/>); на звук не отвечает, цвета — из настроек лавы.</summary>
    Lava,
}

public enum BarsThickness
{
    Thin,
    Normal,
    Thick,
}

public enum BarsSensitivity
{
    Low,
    Normal,
    High,
}

/// <summary>Как рисовать визуализатор: толщина полос и зазор (в точках), усиление уровней, пики, свечение.</summary>
public sealed record BarsOptions(double BarWidth, double Gap, double Gain, bool Peaks, bool Glow)
{
    public static BarsOptions Default { get; } = From(new AppSettings());

    public static BarsOptions From(AppSettings settings)
    {
        // Зазор растёт с толщиной медленно: у толстых полос он 2–3 точки, у тонких 1–2.
        var width = Tuning.BarWidth(settings);
        var gap = width <= 1 ? 1.0 : width >= 6 ? 3.0 : 2.0;
        return new BarsOptions(width, gap, Tuning.Gain(settings) / 100, settings.BarsPeaks, settings.BarsGlow);
    }

    /// <summary>Уровень с усилением: громче потолка не бывает, тишина остаётся тишиной.</summary>
    public double Amplify(double level) => Math.Clamp(level * Gain, 0, 1);
}

public enum BarsWidth
{
    Narrow,
    Medium,
    Wide,
}

public enum BarsPlacement
{
    NearTray,
    NextToWidget,
    Hidden,
}

/// <summary>Где остановилась музыка: восстанавливается при следующем запуске на паузе.</summary>
public sealed partial record LastSession(string VideoId, string PlaylistId, int Position)
{
    [GeneratedRegex("^[A-Za-z0-9_-]{2,80}$")]
    private static partial Regex PlaylistIdPattern();

    public bool IsValid =>
        YtmUrls.IsValidVideoId(VideoId)
        && (PlaylistId.Length == 0 || PlaylistIdPattern().IsMatch(PlaylistId))
        && Position >= 0;
}

public sealed record AppSettings
{
    /// <summary>false: по умолчанию включается «Трек», а не клип.</summary>
    public bool ShowVideo { get; init; }

    public bool StartWithWindows { get; init; } = true;

    public BarsPalette BarsPalette { get; init; } = BarsPalette.Cover;

    public BarsMode BarsMode { get; init; } = BarsMode.Bars;

    public BarsPlacement BarsPlacement { get; init; } = BarsPlacement.NearTray;

    public BarsWidth BarsWidth { get; init; } = BarsWidth.Narrow;

    /// <summary>Свои цвета полосок: 1–6 цветов и их длины, «FF5C93,FFB35C|30,70» (см. <see cref="ColorSpread"/>).</summary>
    public string BarsCustomColors { get; init; } = "FF5C93,FFB35C";

    /// <summary>Сохранённые наборы своих цветов, до 5, через «;» (см. <see cref="ColorProfiles"/>). Строка: настройки сравниваются по значению.</summary>
    public string BarsColorProfiles { get; init; } = "";

    public BarsThickness BarsThickness { get; init; } = BarsThickness.Normal;

    public BarsSensitivity BarsSensitivity { get; init; } = BarsSensitivity.Normal;

    /// <summary>Пики над полосами (эквалайзер, сегменты LED).</summary>
    public bool BarsPeaks { get; init; } = true;

    /// <summary>Мягкое свечение у линий (волна, осциллограф).</summary>
    public bool BarsGlow { get; init; } = true;

    /// <summary>Полоски уменьшены до маленькой кнопки; клик по ней возвращает размер.</summary>
    public bool BarsCollapsed { get; init; }

    /// <summary>Тема блоков на панели задач: стеклянная; выключено — стандартная, плоская.</summary>
    public bool GlassWidgets { get; init; } = true;

    public TintLevel GlassTint { get; init; } = TintLevel.Medium;

    public FillLevel GlassFill { get; init; } = FillLevel.Light;

    public CornerStyle GlassCorners { get; init; } = CornerStyle.Medium;

    public bool GlassSheen { get; init; } = true;

    public bool GlassEdge { get; init; } = true;

    /// <summary>Цвет обложки медленно перетекает внутри стекла, пока играет музыка.</summary>
    public bool GlassMotion { get; init; } = true;

    /// <summary>Цвета лавы в стекле и в визуализаторе «Лава» (<see cref="LavaPalettes"/>).</summary>
    public LavaPalette LavaPalette { get; init; } = LavaPalette.Cover;

    /// <summary>Свои цвета лавы, «RRGGBB»: шарики (воск), вода и фон сверху.</summary>
    public string LavaWax { get; init; } = "FF8A1F";

    public string LavaLiquid { get; init; } = "2C4ED6";

    public string LavaBackground { get; init; } = "070C1D";

    /// <summary>Скорость лавы, 1 — как в наброске; от <see cref="LavaPalettes.MinSpeed"/> до <see cref="LavaPalettes.MaxSpeed"/>.</summary>
    public double LavaSpeed { get; init; } = 1;

    /// <summary>Стеклянная тема и в окне программы: размытая обложка за полупрозрачными панелями сайта.</summary>
    public bool GlassPage { get; init; } = true;

    /// <summary>За стеклом окна программы — та же лава, что под стеклом виджета, а не размытая обложка (12.11.2026).</summary>
    public bool PageLava { get; init; } = true;

    /// <summary>Насколько видна лава за стеклом окна программы, 10–100.</summary>
    public double PageLavaPercent { get; init; } = 60;

    /// <summary>
    /// Лава под блоками на панели — отдельный выключатель у каждой темы (просьба владельца 12.11.2026: «Стеклянная» сама по
    /// себе без лавы, лава подключается дополнительно). Насколько видна — <see cref="GlassTintPercent"/>.
    /// </summary>
    public bool GlassLava { get; init; }

    public bool StandardLava { get; init; }

    public TintLevel StandardTint { get; init; } = TintLevel.Off;

    public FillLevel StandardFill { get; init; } = FillLevel.Medium;

    public CornerStyle StandardCorners { get; init; } = CornerStyle.Small;

    /// <summary>Кнопки виджета и их порядок (см. <see cref="Core.WidgetButtons"/>). Строка: настройки сравниваются по значению.</summary>
    public string WidgetButtons { get; init; } = Core.WidgetButtons.DefaultText;

    /// <summary>Кнопки всплывающего плеера до конструктора рядов: четыре части через «;». Читается только для переноса в <see cref="FlyoutRows"/>.</summary>
    public string FlyoutButtons { get; init; } = "like,|,pin,|,dislike;volume,mix;shuffle,previous,play,next,repeat;copy,clip,open";

    /// <summary>Ряды всплывающего плеера (см. <see cref="Core.FlyoutButtons"/>). Пусто — собрать из прежних настроек.</summary>
    public string? FlyoutRows { get; init; }

    /// <summary>Кнопки программы на сайте в окне (см. <see cref="Core.PageButtons"/>).</summary>
    public string PageButtons { get; init; } = Core.PageButtons.DefaultText;

    /// <summary>Во всплывающем плеере был ряд перемотки (до конструктора рядов; читается только для переноса).</summary>
    public bool FlyoutSeek { get; init; } = true;

    /// <summary>Во всплывающем плеере была лента фильтров (до конструктора рядов; читается только для переноса).</summary>
    public bool FlyoutChips { get; init; } = true;

    /// <summary>Блок громкости на панели задач рядом с виджетом.</summary>
    public bool ShowVolumeBlock { get; init; } = true;

    public LastSession? LastSession { get; init; }

    /// <summary>
    /// Звук был выключен, когда программа работала последний раз. Сайт этого не помнит, а на время восстановления песни звук
    /// выключает сама программа и потом включает: после выхода выключенный звук включался (жалоба владельца 11.11.2026).
    /// </summary>
    public bool LastMuted { get; init; }

    /// <summary>Запомнить выключенный звук: только когда песня есть и не восстанавливается (тогда звук выключен программой).</summary>
    public static bool ShouldRememberMuted(PlayerState state, bool saved, bool restoreAsked) =>
        restoreAsked && state is { HasTrack: true, Restoring: false } && state.Muted != saved;

    /// <summary>Куда пользователь перетащил мини-экран клипа (пиксели экрана); null: у левого края над панелью.</summary>
    public int? MiniLeft { get; init; }

    public int? MiniTop { get; init; }

    /// <summary>Размер мини-экрана после растягивания (пиксели); null: обычный 328×190.</summary>
    public int? MiniWidth { get; init; }

    public int? MiniHeight { get; init; }

    /// <summary>Окно истории действий не закрывается при щелчке мимо.</summary>
    public bool HistoryPinned { get; init; }

    /// <summary>Мини-экран поверх всех окон.</summary>
    public bool MiniOnTop { get; init; } = true;

    /// <summary>Куда перетащили всплывающее окно плеера (пиксели экрана); null: над виджетом.</summary>
    public int? FlyoutLeft { get; init; }

    public int? FlyoutTop { get; init; }

    /// <summary>Булавка: окно плеера не закрывается при клике мимо.</summary>
    public bool FlyoutPinned { get; init; }

    /// <summary>Сочетания клавиш на всю систему (<see cref="HotkeyMap"/>); пустая строка — сочетания нет.</summary>
    public bool HotkeysEnabled { get; init; } = true;

    public string HotkeyPlayPause { get; init; } = "Ctrl+Alt+Space";

    public string HotkeyNext { get; init; } = "Ctrl+Alt+Right";

    public string HotkeyPrevious { get; init; } = "Ctrl+Alt+Left";

    public string HotkeyVolumeUp { get; init; } = "Ctrl+Alt+Up";

    public string HotkeyVolumeDown { get; init; } = "Ctrl+Alt+Down";

    /// <summary>Сочетания остальных действий (<see cref="HotkeyMap"/>): «Mute=Ctrl+Alt+M;Like=…». Сначала у них сочетаний нет.</summary>
    public string HotkeysMore { get; init; } = "";

    /// <summary>На сколько меняет громкость одно нажатие сочетания, 1–20.</summary>
    public int HotkeyVolumeStep { get; init; } = HotkeyMap.VolumeStep;

    /// <summary>На сколько секунд перематывает сочетание «вперёд / назад», 5–60.</summary>
    public int HotkeySeekStep { get; init; } = 10;

    /// <summary>Своё время таймера сна, минут: запоминается для следующего раза.</summary>
    public int SleepCustomMinutes { get; init; } = 45;

    /// <summary>Сколько песен доиграть у варианта «Через несколько песен».</summary>
    public int SleepCustomTracks { get; init; } = 3;

    /// <summary>Карточка новой песни над панелью задач (<see cref="TrackToast"/>).</summary>
    public bool TrackToast { get; init; } = true;

    /// <summary>Сколько секунд видна карточка новой песни, 2–15.</summary>
    public int TrackToastSeconds { get; init; } = 4;

    /// <summary>Таймер сна плавно убавляет громкость перед паузой, потом возвращает её.</summary>
    public bool SleepFade { get; init; } = true;

    /// <summary>Сколько секунд длится затихание перед паузой, 5–60. Минута была слишком долгой (владелец, 12.11.2026).</summary>
    public int SleepFadeSeconds { get; init; } = 15;

    // Числа ползунков (Tuning). null — не трогали: значение берётся из прежнего варианта выше.

    public double? BarsWidthDip { get; init; }

    public double? BarsBarWidth { get; init; }

    public double? BarsGainPercent { get; init; }

    public double? GlassTintPercent { get; init; }

    public double? StandardTintPercent { get; init; }

    public double? GlassFillPercent { get; init; }

    public double? StandardFillPercent { get; init; }

    public double? GlassRadius { get; init; }

    public double? StandardRadius { get; init; }
}

/// <summary>Сохранённые наборы своих цветов визуализатора.</summary>
public static class ColorProfiles
{
    public const int Max = 5;

    public static IReadOnlyList<string> Parse(string saved) =>
        saved.Split(';', StringSplitOptions.RemoveEmptyEntries).Where(p => CoverColors.Parse(p).Count > 0).Take(Max).ToList();

    /// <summary>Добавить набор; такой же уже есть или мест нет — список прежний.</summary>
    public static string Add(string saved, string colors)
    {
        var list = Parse(saved);
        return list.Count >= Max || list.Contains(colors) ? saved : string.Join(";", list.Append(colors));
    }

    public static string Remove(string saved, int index) =>
        string.Join(";", Parse(saved).Where((_, i) => i != index));
}

/// <summary>Прямоугольник в пикселях экрана.</summary>
public readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;

    public int OverlapArea(PixelRect other)
    {
        var w = Math.Min(Right, other.Right) - Math.Max(Left, other.Left);
        var h = Math.Min(Bottom, other.Bottom) - Math.Max(Top, other.Top);
        return w > 0 && h > 0 ? w * h : 0;
    }
}

public static class MiniPlacement
{
    /// <summary>Доля мини-экрана, которая должна остаться на каком-то мониторе, чтобы взять сохранённое место.</summary>
    public const double MinVisibleShare = 0.6;

    public const int MinWidth = 240;
    public const int MaxWidth = 1280;

    /// <summary>Всплывающее окно над виджетом по его центру, не шире края рабочей области.</summary>
    public static PixelRect Above(PixelRect widget, PixelRect workArea, int width, int height, int gap) =>
        new(Math.Clamp((widget.Left + widget.Right) / 2 - width / 2, workArea.Left, workArea.Right - width),
            widget.Top - height - gap, width, height);

    public static PixelRect Choose(AppSettings settings, PixelRect aboveWidget, IEnumerable<PixelRect> workAreas)
    {
        var size = settings is { MiniWidth: { } w, MiniHeight: { } h } && w >= MinWidth && w <= MaxWidth && h > 0
            ? (w, h)
            : (aboveWidget.Width, aboveWidget.Height);
        if (settings.MiniLeft is not { } left || settings.MiniTop is not { } top)
            return aboveWidget with { Width = size.Item1, Height = size.Item2 };
        return VisibleOr(new PixelRect(left, top, size.Item1, size.Item2), aboveWidget, workAreas);
    }

    /// <summary>Окно сдвинуто внутрь рабочей области. Если не помещается, виден его верх.</summary>
    public static PixelRect InsideArea(PixelRect window, PixelRect area) => window with
    {
        Left = Math.Max(area.Left, Math.Min(window.Left, area.Right - window.Width)),
        Top = Math.Max(area.Top, Math.Min(window.Top, area.Bottom - window.Height)),
    };

    /// <summary>Окно поменяло высоту: низ остаётся на месте, меняется верх.</summary>
    public static PixelRect KeepBottom(PixelRect window, int oldHeight) =>
        window with { Top = window.Top + oldHeight - window.Height };

    /// <summary>Сохранённое место окна, если оно хотя бы на 60% видно на каком-то мониторе, иначе запасное.</summary>
    public static PixelRect VisibleOr(PixelRect saved, PixelRect fallback, IEnumerable<PixelRect> workAreas)
    {
        var area = (double)saved.Width * saved.Height;
        return workAreas.Any(a => saved.OverlapArea(a) >= area * MinVisibleShare) ? saved : fallback;
    }

    /// <summary>
    /// Растягивание за угол: видео внутри рамки border остаётся 16:9. Ширину задаёт пользователь,
    /// высота подстраивается; противоположный угол остаётся на месте (draggingLeft/draggingTop — какой угол тянут).
    /// </summary>
    public static PixelRect KeepAspect(PixelRect proposed, bool draggingLeft, bool draggingTop, int border)
    {
        var width = Math.Clamp(proposed.Width, MinWidth, MaxWidth);
        var video = width - 2 * border;
        var height = (int)Math.Round(video * 9.0 / 16.0) + 2 * border;
        var left = draggingLeft ? proposed.Right - width : proposed.Left;
        var top = draggingTop ? proposed.Bottom - height : proposed.Top;
        return new PixelRect(left, top, width, height);
    }
}

/// <summary>settings.json в %LOCALAPPDATA%\YtmBar. Битый или чужой файл даёт настройки по умолчанию.</summary>
public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private const int ReadAttempts = 4;
    private static readonly TimeSpan ReadRetryDelay = TimeSpan.FromMilliseconds(150);

    // Файл не прочитался и ещё не скопирован в сторону: следующее сохранение затёрло бы его.
    private bool _unreadable;

    /// <summary>Куда откладывается файл, который не прочитался.</summary>
    public static string BadCopy(string path) => Path.ChangeExtension(path, ".bad.json");

    public AppSettings Load()
    {
        if (!File.Exists(path))
            return new AppSettings();
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(Migrate(ReadText()), Options) ?? new AppSettings();
            return settings.LastSession is { IsValid: false } ? settings with { LastSession = null } : settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            Log.Warn($"Настройки не прочитались ({ex.Message}), беру значения по умолчанию");
            _unreadable = true;
            KeepUnreadable();
            return new AppSettings();
        }
    }

    // Файл может на миг держать антивирус или резервное копирование: тогда пробуем ещё.
    private string ReadText()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException) when (attempt < ReadAttempts)
            {
                Thread.Sleep(ReadRetryDelay);
            }
        }
    }

    private void KeepUnreadable()
    {
        if (!_unreadable)
            return;
        try
        {
            File.Copy(path, BadCopy(path), overwrite: true);
            _unreadable = false;
            Log.Warn($"Прежние настройки отложены в {Path.GetFileName(BadCopy(path))}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Прежние настройки не удалось отложить: {ex.Message}");
        }
    }

    // Варианты, убранные из настроек 01.11 и 09.11.2026. Неизвестное значение сбросило бы все настройки разом.
    private static string Migrate(string json)
    {
        json = Regex.Replace(json, "(\"BarsPalette\"\\s*:\\s*)\"(Sunset|YouTubeRed)\"", "$1\"Cover\"");
        // 09.11.2026 убраны повторы: «Зеркальные» почти как «Столбики от середины», «Пиксели» почти как «Сегменты LED».
        json = Regex.Replace(json, "(\"BarsMode\"\\s*:\\s*)\"Mirror\"", "$1\"Bars\"");
        return Regex.Replace(json, "(\"BarsMode\"\\s*:\\s*)\"(Dots|Pixel)\"", "$1\"Led\"");
    }

    /// <summary>Пишет во временный файл и подменяет, чтобы обрыв питания не оставил полфайла.</summary>
    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            KeepUnreadable();
            if (_unreadable)
                return; // отложить не вышло: прежние настройки важнее новых
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Нет прав: portable-версия распакована в защищённую папку. Работаем без сохранения.
            Log.Error("Настройки не сохранились", ex);
        }
    }
}
