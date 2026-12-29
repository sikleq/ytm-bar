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

    /// <summary>{"type":"likeFailed","videoId":"...","message":"..."}: сайт не принял отметку.</summary>
    public static (string VideoId, string Message)? TryParseLikeFailed(string json)
    {
        if (ReadField(json, "likeFailed", "videoId") is not { } videoId || !YtmUrls.IsValidVideoId(videoId))
            return null;
        var message = ReadField(json, "likeFailed", "message") ?? "";
        return (videoId, message.Length <= MaxLength ? message : message[..MaxLength]);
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
    /// <summary>Вернуть мини-экран на место по умолчанию (у левого края над панелью, обычный размер).</summary>
    ResetMini,
    /// <summary>Открыть или закрыть всплывающее окно плеера (то же, что клик по названию в виджете).</summary>
    ToggleFlyout,
    /// <summary>Ctrl+Z: отменить последнее действие с песней.</summary>
    Undo,
    /// <summary>Открыть или закрыть ползунок громкости над блоком на панели (то же, что клик по блоку).</summary>
    ToggleVolume,
    /// <summary>Кнопка «История действий» в верхней панели сайта.</summary>
    ShowHistory,
    /// <summary>Пункт «Настройки» в левой панели сайта: вкладка настроек в окне.</summary>
    ShowSettings,
    /// <summary>Кнопка мини-экрана «Поверх экрана».</summary>
    ToggleMiniOnTop,
    /// <summary>Нажали «Нравится» (песня ещё без этой отметки): сердце в визуализаторе.</summary>
    ReactLike,
    /// <summary>Нажали «Не нравится»: грустное лицо в визуализаторе. По отметке не дождаться: сайт сразу переключает песню.</summary>
    ReactDislike,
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
            "reactLike" => PageCommand.ReactLike,
            "reactDislike" => PageCommand.ReactDislike,
            _ => null,
        };
}
