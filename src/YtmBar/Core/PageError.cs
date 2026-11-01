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
    /// <summary>Вернуть мини-экран на место по умолчанию (над виджетом, обычный размер).</summary>
    ResetMini,
    /// <summary>Открыть или закрыть всплывающее окно плеера (то же, что клик по названию в виджете).</summary>
    ToggleFlyout,
    /// <summary>Ctrl+Z: отменить последнее действие с песней.</summary>
    Undo,
    /// <summary>Открыть или закрыть ползунок громкости над блоком на панели (то же, что клик по блоку).</summary>
    ToggleVolume,
    /// <summary>Кнопка «История действий» в верхней панели сайта.</summary>
    ShowHistory,
    /// <summary>Кнопка «Настройки YTM Bar» в верхней панели сайта: меню настроек у курсора.</summary>
    ShowSettings,
    /// <summary>Кнопка мини-экрана «Поверх экрана».</summary>
    ToggleMiniOnTop,
}

public static class PageCommands
{
    /// <summary>{"type":"command","name":"exitMini"} → команда. Неизвестные команды не принимаются.</summary>
    public static PageCommand? TryParse(string json) =>
        PageError.ReadField(json, "command", "name") switch
        {
            "exitMini" => PageCommand.ExitMini,
            "toggleMini" => PageCommand.ToggleMini,
            "resetMini" => PageCommand.ResetMini,
            "toggleFlyout" => PageCommand.ToggleFlyout,
            "undo" => PageCommand.Undo,
            "toggleVolume" => PageCommand.ToggleVolume,
            "showHistory" => PageCommand.ShowHistory,
            "showSettings" => PageCommand.ShowSettings,
            "toggleMiniOnTop" => PageCommand.ToggleMiniOnTop,
            _ => null,
        };
}
