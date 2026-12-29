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

    public event EventHandler<PageCommand>? CommandReceived;

    /// <summary>Сайт не принял отметку, поставленную запросом (отмена из истории). В событии videoId.</summary>
    public event EventHandler<string>? LikeFailed;

    public PlayerState State { get; private set; } = PlayerState.Empty;

    /// <summary>Процесс браузера WebView2: в его дереве играет звук (нужен для полосок).</summary>
    public uint? BrowserProcessId
    {
        get
        {
            try
            {
                return _core.BrowserProcessId;
            }
            catch (InvalidOperationException)
            {
                return null; // WebView2 закрыт
            }
        }
    }

    public static async Task<PlayerBridge> AttachAsync(CoreWebView2 core)
    {
        var bridge = new PlayerBridge(core);
        await core.AddScriptToExecuteOnDocumentCreatedAsync(LoadPageScript());
        core.WebMessageReceived += bridge.OnWebMessage;
        return bridge;
    }

    public Task<bool> PlayPauseAsync() => CallAsync("playPause()");

    /// <summary>Поставить на паузу (не переключатель): для таймера сна.</summary>
    public Task<bool> PauseAsync() => CallAsync("pause()");

    public Task<bool> NextAsync() => CallAsync("next()");

    public Task<bool> PreviousAsync() => CallAsync("previous()");

    public Task<bool> SeekAsync(int seconds) => CallAsync($"seek({Math.Max(0, seconds)})");

    /// <summary>Громкость по шкале ползунка сайта 0..100.</summary>
    /// <param name="keepMuted">Не включать выключенный звук (возврат громкости после таймера сна).</param>
    public Task<bool> SetVolumeAsync(int volume, bool keepMuted = false) =>
        CallAsync($"setVolume({Math.Clamp(volume, 0, 100)}, {Js(keepMuted)})");

    public Task<bool> ToggleMuteAsync() => CallAsync("toggleMute()");

    public Task<bool> ShuffleAsync() => CallAsync("shuffle()");

    public Task<bool> CycleRepeatAsync() => CallAsync("cycleRepeat()");

    public Task<bool> SelectChipAsync(int index) =>
        index < 0 ? Task.FromResult(false) : CallAsync($"selectChip({index})");

    public Task<bool> LikeAsync() => CallAsync("like()");

    public Task<bool> DislikeAsync() => CallAsync("dislike()");

    /// <summary>Микс по текущей песне: включить или выключить (вернуть прежнюю очередь).</summary>
    public Task<bool> ToggleMixAsync() => CallAsync("toggleMix()");

    /// <summary>
    /// Отметить любую песню, не нажимая кнопки сайта (запросом сайта): у песни, которая уже не играет,
    /// или дизлайк без переключения песни. Ответ сайта приходит позже, ошибка — в журнал.
    /// </summary>
    public Task<bool> SetLikeAsync(string videoId, LikeStatus status)
    {
        if (LikeCode(status) is not { } code || !YtmUrls.IsValidVideoId(videoId))
            return Task.FromResult(false);
        return CallAsync($"setLike({JsonSerializer.Serialize(videoId)}, '{code}')");
    }

    /// <summary>Вернуться к песне и поставить отметку кнопкой сайта: <paramref name="keepPause"/> оставляет паузу.</summary>
    public Task<bool> ReturnWithLikeAsync(string videoId, LikeStatus status, string playlistId, bool keepPause)
    {
        if (LikeCode(status) is not { } code || !YtmUrls.IsValidVideoId(videoId))
            return Task.FromResult(false);
        return CallAsync($"returnWithLike({JsonSerializer.Serialize(videoId)}, '{code}', {JsonSerializer.Serialize(playlistId)}, {Js(keepPause)})");
    }

    private static string? LikeCode(LikeStatus status) => status switch
    {
        LikeStatus.Like => "LIKE",
        LikeStatus.Dislike => "DISLIKE",
        LikeStatus.Indifferent => "INDIFFERENT",
        _ => null,
    };

    /// <summary>Снова включить песню в той же очереди.</summary>
    public Task<bool> PlayTrackAsync(string videoId, string playlistId) =>
        YtmUrls.IsValidVideoId(videoId)
            ? CallAsync($"playTrack({JsonSerializer.Serialize(videoId)}, {JsonSerializer.Serialize(playlistId)})")
            : Task.FromResult(false);

    public Task<bool> SetMiniAsync(bool on) => CallAsync($"setMini({Js(on)})");

    public Task<bool> SetMiniOnTopAsync(bool on) => CallAsync($"setMiniOnTop({Js(on)})");

    public Task<bool> SetAudioOnlyAsync(bool audioOnly) => CallAsync($"setPrefs({{ audioOnly: {Js(audioOnly)} }})");

    public Task<bool> SetGlassPageAsync(bool on) => CallAsync($"setPrefs({{ glassPage: {Js(on)} }})");

    /// <summary>Лава за стеклом окна вместо размытой обложки (кадры шлёт <see cref="PostLavaFrame"/>).</summary>
    public Task<bool> SetPageLavaAsync(bool on, double percent) => CallAsync(
        $"setPrefs({{ lavaPage: {Js(on)}, lavaOpacity: {(Math.Clamp(percent, 10, 100) / 100).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} }})");

    /// <summary>
    /// Кадр лавы странице сообщением, а не скриптом: 12 раз в секунду по ~10 КБ, разбирать его как код незачем.
    /// </summary>
    public void PostLavaFrame(string dataUrl)
    {
        try
        {
            _core.PostWebMessageAsString("lava:" + dataUrl);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Log.Warn($"Кадр лавы не дошёл до страницы: {ex.Message}");
        }
    }

    /// <summary>Расстановка кнопок программы на сайте (<see cref="PageButtons"/>), уже проверенная.</summary>
    public Task<bool> SetPageButtonsAsync(string layout) =>
        CallAsync($"setPrefs({{ buttons: {JsonSerializer.Serialize(PageButtons.Parse(layout).Format())} }})");

    /// <summary>Цвет прогресса в панели плеера, «RRGGBB»; пустая строка — обычный белый.</summary>
    public Task<bool> SetAccentAsync(string hex) => CallAsync($"setPrefs({{ accent: '#{(hex.Length == 0 ? "fff" : hex)}' }})");

    /// <summary>Открыть последний трек на паузе с той же секунды.</summary>
    /// <param name="resumePlaying">Продолжить играть, а не встать на паузу: песня играла до самоперезапуска программы.</param>
    /// <param name="muted">Звук был выключен до самоперезапуска.</param>
    public Task<bool> RestoreAsync(LastSession session, bool resumePlaying = false, bool muted = false)
    {
        if (!session.IsValid)
            return Task.FromResult(false);
        var json = JsonSerializer.Serialize(new { videoId = session.VideoId, playlistId = session.PlaylistId, position = session.Position, resume = resumePlaying, muted });
        return CallAsync($"restore({json})");
    }

    private static string Js(bool value) => value ? "true" : "false";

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
        var json = e.WebMessageAsJson;
        if (PageError.TryParse(json) is { } pageError)
        {
            Log.Warn($"Ошибка скрипта на странице: {pageError}");
            return;
        }
        if (PageError.TryParseLikeFailed(json) is { } failed)
        {
            Log.Warn($"Отметка не поставлена: {failed.Message}");
            LikeFailed?.Invoke(this, failed.VideoId);
            return;
        }
        if (PageCommands.TryParse(json) is { } command)
        {
            CommandReceived?.Invoke(this, command);
            return;
        }
        var state = PlayerState.Parse(json);
        if (state is null)
        {
            Log.Warn($"Непонятное сообщение страницы: {Truncate(json, 200)}");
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
