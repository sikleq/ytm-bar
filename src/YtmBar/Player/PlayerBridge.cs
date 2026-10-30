using System.IO;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using YtmBar.Core;

namespace YtmBar.Player;

/// <summary>Управление плеером на странице music.youtube.com через player.js.</summary>
public sealed class PlayerBridge
{
    private readonly CoreWebView2 _core;

    private PlayerBridge(CoreWebView2 core) => _core = core;

    public event EventHandler<PlayerState>? StateChanged;

    public PlayerState State { get; private set; } = PlayerState.Empty;

    public static async Task<PlayerBridge> AttachAsync(CoreWebView2 core)
    {
        var bridge = new PlayerBridge(core);
        await core.AddScriptToExecuteOnDocumentCreatedAsync(LoadPageScript());
        core.WebMessageReceived += bridge.OnWebMessage;
        return bridge;
    }

    public Task<bool> PlayPauseAsync() => CallAsync("playPause()");

    public Task<bool> NextAsync() => CallAsync("next()");

    public Task<bool> PreviousAsync() => CallAsync("previous()");

    /// <summary>Микс (радио) по текущей песне.</summary>
    public Task<bool> StartRadioAsync()
    {
        var id = State.VideoId;
        if (!YtmUrls.IsValidVideoId(id))
            return Task.FromResult(false);
        return CallAsync($"startRadio({JsonSerializer.Serialize(id)})");
    }

    private async Task<bool> CallAsync(string call)
    {
        try
        {
            var result = await _core.ExecuteScriptAsync($"window.__ytmBar ? window.__ytmBar.{call} : false");
            if (result != "true")
                Log.Warn($"Команда {call} не выполнилась (страница ответила {result})");
            return result == "true";
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Log.Error($"Команда {call} упала", ex);
            return false;
        }
    }

    private void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!YtmUrls.IsFromYtMusic(e.Source))
            return;
        if (PageError.TryParse(e.WebMessageAsJson) is { } pageError)
        {
            Log.Warn($"Ошибка скрипта на странице: {pageError}");
            return;
        }
        var state = PlayerState.Parse(e.WebMessageAsJson);
        if (state is null)
        {
            Log.Warn($"Непонятное сообщение страницы: {Truncate(e.WebMessageAsJson, 200)}");
            return;
        }
        State = state;
        StateChanged?.Invoke(this, state);
    }

    private static string LoadPageScript() =>
        ReadResource("YtmBar.Assets.icons.js") + "\n" + ReadResource("YtmBar.Assets.player.js");

    private static string ReadResource(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Нет встроенного ресурса {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";
}
