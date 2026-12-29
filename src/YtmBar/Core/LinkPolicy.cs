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

    // Только страницы входа, а не любой Google: на sites.google.com и script.google.com страницы пишут посторонние, а google.xyz
    // может принадлежать кому угодно. Адресной строки в окне нет, и поддельный вход там не отличить (проверка 29.12.2026).
    [GeneratedRegex(@"^(accounts\.google\.(com|[a-z]{2}|com?\.[a-z]{2})|(myaccount|gds|consent|www)\.google\.com)$")]
    private static partial Regex GoogleHost();

    /// <summary>Адрес для журнала: только схема и сайт. В адресах входа бывают почта и одноразовые ключи.</summary>
    public static string ForLog(string? url) =>
        !Uri.TryCreate(url, UriKind.Absolute, out var uri) ? "без адреса" : uri.Host.Length > 0 ? $"{uri.Scheme}://{uri.Host}" : $"{uri.Scheme}:";

    public static LinkTarget Classify(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return LinkTarget.Blocked;
        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
            return LinkTarget.Blocked;

        var host = uri.Host.ToLowerInvariant();
        return uri.Scheme == Uri.UriSchemeHttps && (InAppHosts.Contains(host) || GoogleHost().IsMatch(host))
            ? LinkTarget.InApp
            : LinkTarget.External;
    }
}
