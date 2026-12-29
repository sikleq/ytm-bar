using System.Text.Json;

namespace YtmBar.Core;

public enum LikeStatus
{
    Unknown,
    Indifferent,
    Like,
    Dislike,
}

public enum RepeatMode
{
    None,
    All,
    One,
}

/// <summary>Фильтр очереди микса на сайте: «Все», «Популярное», «Редкие треки», настроения, годы.</summary>
public sealed record MixChip(string Text, bool Selected);

/// <summary>Что сейчас играет. Приходит из player.js по событиям видео и раз в секунду, если что-то изменилось.</summary>
public sealed record PlayerState(
    string VideoId,
    string Title,
    string Artist,
    string Artwork,
    bool Playing,
    int Position,
    int Duration,
    string PlaylistId,
    LikeStatus Like = LikeStatus.Unknown,
    bool HasVideo = false,
    bool MixActive = false,
    bool Mini = false,
    int Volume = 0,
    bool Muted = false,
    RepeatMode Repeat = RepeatMode.None,
    IReadOnlyList<MixChip>? Chips = null,
    bool LikeSettled = true,
    bool Restoring = false,
    // Второй вариант той же песни: у трека его клип, у клипа его трек.
    string PairVideoId = "",
    // Название ещё от прошлой песни.
    bool TitleLate = false)
{
    public const int TrayTextLimit = 127;
    private const int MaxChips = 30;
    private const int MaxChipText = 40;

    public IReadOnlyList<MixChip> MixChips => Chips ?? [];

    public static PlayerState Empty { get; } = new("", "", "", "", false, 0, 0, "");

    public bool HasTrack => YtmUrls.IsValidVideoId(VideoId) && Title.Length > 0;

    /// <summary>Верхняя строка виджета на панели: без песни там название программы.</summary>
    public string WidgetTitle => HasTrack ? Title : "YTM Bar";

    /// <summary>Нижняя строка виджета на панели.</summary>
    public string WidgetSubtitle => HasTrack ? Artist : "Песня не выбрана";

    /// <summary>Разбирает сообщение страницы. Не состояние или битый JSON: null.</summary>
    public static PlayerState? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || Str(root, "type") != "state")
                return null;
            return new PlayerState(
                Str(root, "videoId"),
                Str(root, "title"),
                Str(root, "artist"),
                Str(root, "artwork"),
                Bool(root, "playing"),
                Int(root, "position"),
                Int(root, "duration"),
                Str(root, "playlistId"),
                ParseLike(Str(root, "likeStatus")),
                Bool(root, "hasVideo"),
                Bool(root, "mixActive"),
                Bool(root, "mini"),
                Math.Clamp(Int(root, "volume"), 0, 100),
                Bool(root, "muted"),
                Str(root, "repeat") switch { "ALL" => RepeatMode.All, "ONE" => RepeatMode.One, _ => RepeatMode.None },
                ParseChips(root),
                Bool(root, "likeSettled"),
                Bool(root, "restoring"),
                Str(root, "pairVideoId"),
                Bool(root, "titleLate"));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public string ToTrayText()
    {
        var text = HasTrack ? $"{Artist} — {Title}".Trim(' ', '—') : "YTM Bar";
        return text.Length <= TrayTextLimit ? text : text[..(TrayTextLimit - 1)] + "…";
    }

    // Текст со страницы: обрезаем длину и количество, чтобы чужая разметка не раздула окно.
    private static IReadOnlyList<MixChip> ParseChips(JsonElement root)
    {
        if (!root.TryGetProperty("chips", out var chips) || chips.ValueKind != JsonValueKind.Array)
            return [];
        var list = new List<MixChip>();
        foreach (var chip in chips.EnumerateArray())
        {
            if (chip.ValueKind != JsonValueKind.Object || list.Count >= MaxChips)
                continue;
            var text = Str(chip, "text").Trim();
            if (text.Length == 0)
                continue;
            list.Add(new MixChip(text.Length <= MaxChipText ? text : text[..MaxChipText], Bool(chip, "selected")));
        }
        return list;
    }

    private static LikeStatus ParseLike(string value) => value switch
    {
        "LIKE" => LikeStatus.Like,
        "DISLIKE" => LikeStatus.Dislike,
        "INDIFFERENT" => LikeStatus.Indifferent,
        _ => LikeStatus.Unknown,
    };

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static bool Bool(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static int Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;
}
