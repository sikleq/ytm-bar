using System.Text.RegularExpressions;

namespace YtmBar.Core;

public static partial class YtmUrls
{
    public const string Home = "https://music.youtube.com/";

    [GeneratedRegex("^[A-Za-z0-9_-]{11}$")]
    private static partial Regex VideoIdPattern();

    /// <summary>Ссылка на песню, чтобы ей поделиться; null, если номер неверный.</summary>
    public static string? ShareLink(string? videoId) =>
        IsValidVideoId(videoId) ? $"{Home}watch?v={videoId}" : null;

    public static bool IsValidVideoId(string? videoId) =>
        videoId is not null && VideoIdPattern().IsMatch(videoId);

    public static bool IsFromYtMusic(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.Host.Equals("music.youtube.com", StringComparison.OrdinalIgnoreCase);
}
