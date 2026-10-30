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

    /// <summary>Полоски двигаются под звук из колонок, а не случайно.</summary>
    public bool BarsReactToSound { get; init; } = true;

    public LastSession? LastSession { get; init; }

    /// <summary>Куда пользователь перетащил мини-экран клипа (пиксели экрана); null: над виджетом.</summary>
    public int? MiniLeft { get; init; }

    public int? MiniTop { get; init; }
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
    public static PixelRect Choose(int? savedLeft, int? savedTop, PixelRect aboveWidget, IEnumerable<PixelRect> workAreas)
    {
        if (savedLeft is not { } left || savedTop is not { } top)
            return aboveWidget;
        var saved = aboveWidget with { Left = left, Top = top };
        var area = (double)saved.Width * saved.Height;
        return workAreas.Any(w => saved.OverlapArea(w) >= area * MinVisibleShare) ? saved : aboveWidget;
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
        catch (Exception ex) when (ex is JsonException or IOException or NotSupportedException)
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
        catch (IOException ex)
        {
            Log.Error("Настройки не сохранились", ex);
        }
    }
}
