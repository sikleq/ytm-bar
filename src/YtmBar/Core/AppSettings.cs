using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace YtmBar.Core;

public enum BarsPalette
{
    /// <summary>Розовый → оранжевый.</summary>
    Sunset,
    YouTubeRed,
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
    /// <summary>Столбики снизу, как эквалайзер.</summary>
    BarsBottom,
    /// <summary>Две плавные волны.</summary>
    Wave,
    /// <summary>Залитая кривая спектра.</summary>
    Spectrum,
    /// <summary>Столбики из точек.</summary>
    Dots,
    /// <summary>Столбики над серединой и их бледное отражение под ней.</summary>
    Mirror,
    /// <summary>Индикатор из сегментов: зелёные, жёлтые, красные сверху.</summary>
    Led,
    /// <summary>Столбики из квадратных пикселей.</summary>
    Pixel,
    /// <summary>Линия осциллографа, размах по громкости.</summary>
    Scope,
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

    public BarsPalette BarsPalette { get; init; } = BarsPalette.Sunset;

    public BarsMode BarsMode { get; init; } = BarsMode.Bars;

    public BarsPlacement BarsPlacement { get; init; } = BarsPlacement.NearTray;

    public BarsWidth BarsWidth { get; init; } = BarsWidth.Narrow;

    /// <summary>Свои цвета полосок: 1–6 цветов через запятую, «FF5C93,FFB35C» (см. <see cref="CoverColors.Parse"/>).</summary>
    public string BarsCustomColors { get; init; } = "FF5C93,FFB35C";

    /// <summary>Полоски свёрнуты в маленькую кнопку; клик по ней разворачивает обратно.</summary>
    public bool BarsCollapsed { get; init; }

    /// <summary>Полоски двигаются под звук из колонок, а не случайно.</summary>
    public bool BarsReactToSound { get; init; } = true;

    /// <summary>Тема блоков на панели задач: стеклянная; выключено — стандартная, плоская.</summary>
    public bool GlassWidgets { get; init; } = true;

    public TintLevel GlassTint { get; init; } = TintLevel.Medium;

    public FillLevel GlassFill { get; init; } = FillLevel.Light;

    public CornerStyle GlassCorners { get; init; } = CornerStyle.Medium;

    public bool GlassSheen { get; init; } = true;

    public bool GlassEdge { get; init; } = true;

    /// <summary>Цвет обложки медленно перетекает внутри стекла, пока играет музыка.</summary>
    public bool GlassMotion { get; init; } = true;

    /// <summary>Стеклянная тема и в окне программы: размытая обложка за полупрозрачными панелями сайта.</summary>
    public bool GlassPage { get; init; } = true;

    public TintLevel StandardTint { get; init; } = TintLevel.Off;

    public FillLevel StandardFill { get; init; } = FillLevel.Medium;

    public CornerStyle StandardCorners { get; init; } = CornerStyle.Small;

    /// <summary>Блок громкости на панели задач рядом с виджетом.</summary>
    public bool ShowVolumeBlock { get; init; } = true;

    public LastSession? LastSession { get; init; }

    /// <summary>Куда пользователь перетащил мини-экран клипа (пиксели экрана); null: над виджетом.</summary>
    public int? MiniLeft { get; init; }

    public int? MiniTop { get; init; }

    /// <summary>Размер мини-экрана после растягивания (пиксели); null: обычный 240×135.</summary>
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

    /// <summary>
    /// Сохранённое место, если мини-экран там хотя бы на 60% виден на одном из мониторов
    /// (монитор могли отключить), иначе место над виджетом.
    /// </summary>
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

    public AppSettings Load()
    {
        if (!File.Exists(path))
            return new AppSettings();
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? new AppSettings();
            return settings.LastSession is { IsValid: false } ? settings with { LastSession = null } : settings;
        }
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            Log.Warn($"Настройки не прочитались ({ex.Message}), беру значения по умолчанию");
            return new AppSettings();
        }
    }

    /// <summary>Пишет во временный файл и подменяет, чтобы обрыв питания не оставил полфайла.</summary>
    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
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
