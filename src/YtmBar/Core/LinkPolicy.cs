using System.Text.RegularExpressions;

namespace YtmBar.Core;

public enum LinkTarget
{
    /// <summary>Открыть внутри приложения (сам YouTube Music и вход Google).</summary>
    InApp,
    /// <summary>Чужой сайт: открыть в браузере по умолчанию.</summary>
    External,
    /// <summary>Не http(s) или битый адрес: ничего не делать.</summary>
    Blocked,
}

public static partial class LinkPolicy
{
    // Вход в аккаунт идёт через accounts.google.com, www.youtube.com/signin
    // и accounts.google.<страна>/SetSID, поэтому все они остаются внутри приложения.
    private static readonly string[] InAppHosts =
    [
        "music.youtube.com",
        "www.youtube.com",
        "youtube.com",
        "accounts.youtube.com",
        "consent.youtube.com",
    ];

    [GeneratedRegex(@"(^|\.)google\.(com|[a-z]{2,3}|com?\.[a-z]{2})$")]
    private static partial Regex GoogleHost();

    public static LinkTarget Classify(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return LinkTarget.Blocked;
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            return LinkTarget.Blocked;

        var host = uri.Host.ToLowerInvariant();
        return InAppHosts.Contains(host) || GoogleHost().IsMatch(host) ? LinkTarget.InApp : LinkTarget.External;
    }
}
