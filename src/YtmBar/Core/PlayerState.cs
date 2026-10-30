using System.Text.Json;

namespace YtmBar.Core;

public enum LikeStatus
{
    Unknown,
    Indifferent,
    Like,
    Dislike,
}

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
    bool SignedIn,
    LikeStatus Like = LikeStatus.Unknown,
    bool HasVideo = false,
    bool VideoMode = false,
    bool MixActive = false,
    bool Autoplay = false,
    bool Mini = false)
{
    public const int TrayTextLimit = 127;

    public static PlayerState Empty { get; } = new("", "", "", "", false, 0, 0, "", false);

    public bool HasTrack => YtmUrls.IsValidVideoId(VideoId) && Title.Length > 0;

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
                Bool(root, "signedIn"),
                ParseLike(Str(root, "likeStatus")),
                Bool(root, "hasVideo"),
                Bool(root, "videoMode"),
                Bool(root, "mixActive"),
                Bool(root, "autoplay"),
                Bool(root, "mini"));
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
