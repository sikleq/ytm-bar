using System.Text.Json;

namespace YtmBar.Core;

/// <summary>Ошибка скрипта на странице: {"type":"error","message":"..."}.</summary>
public static class PageError
{
    public const int MaxLength = 500;

    public static string? TryParse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var type) || type.GetString() != "error"
                || !root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.String)
                return null;
            var text = message.GetString() ?? "";
            return text.Length <= MaxLength ? text : text[..MaxLength];
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
