using System.Text.Json;

namespace YtmBar.Core;

/// <summary>Служебные сообщения страницы: ошибки скрипта и команды для приложения.</summary>
public static class PageError
{
    public const int MaxLength = 500;

    /// <summary>{"type":"error","message":"..."} → текст ошибки.</summary>
    public static string? TryParse(string json)
    {
        var text = ReadField(json, "error", "message");
        return text is null || text.Length <= MaxLength ? text : text[..MaxLength];
    }

    internal static string? ReadField(string json, string type, string field)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var t) || t.ValueKind != JsonValueKind.String || t.GetString() != type
                || !root.TryGetProperty(field, out var value) || value.ValueKind != JsonValueKind.String)
                return null;
            return value.GetString() ?? "";
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

public enum PageCommand
{
    /// <summary>Кнопка «×» на мини-экране клипа.</summary>
    ExitMini,
    /// <summary>Показать или скрыть мини-экран (то же, что кнопка клипа в виджете).</summary>
    ToggleMini,
}

public static class PageCommands
{
    /// <summary>{"type":"command","name":"exitMini"} → команда. Неизвестные команды не принимаются.</summary>
    public static PageCommand? TryParse(string json) =>
        PageError.ReadField(json, "command", "name") switch
        {
            "exitMini" => PageCommand.ExitMini,
            "toggleMini" => PageCommand.ToggleMini,
            _ => null,
        };
}
