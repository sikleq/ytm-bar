namespace YtmBar.Core;

/// <summary>Текущие настройки приложения: меняются через Update, сохраняются сразу.</summary>
public sealed class SettingsService(SettingsStore store)
{
    public event EventHandler<AppSettings>? Changed;

    public AppSettings Current { get; private set; } = store.Load();

    public void Update(Func<AppSettings, AppSettings> change)
    {
        var next = change(Current);
        if (next == Current)
            return;
        Current = next;
        store.Save(next);
        Changed?.Invoke(this, next);
    }

    /// <summary>Запомнить, где остановилась музыка. Без события Changed: это не настройка, интерфейс не перестраивается.</summary>
    public void SaveSession(LastSession session) => SaveQuietly(s => s with { LastSession = session });

    /// <summary>Сохранить без события Changed (служебные данные: место мини-экрана, последняя песня).</summary>
    public void SaveQuietly(Func<AppSettings, AppSettings> change)
    {
        var next = change(Current);
        if (next == Current)
            return;
        Current = next;
        store.Save(next);
    }
}

/// <summary>Решает, когда записать «где остановилась музыка»: при смене трека или очереди и раз в 15 секунд.</summary>
public sealed class SessionTracker
{
    public static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(15);

    private LastSession? _saved;
    private DateTime _savedAt;

    /// <param name="startedAt">
    /// Сохранённая сессия считается записанной в момент запуска: первые 15 с та же песня не перезаписывается,
    /// пока страница её восстанавливает.
    /// </param>
    public SessionTracker(LastSession? initial, DateTime startedAt)
    {
        _saved = initial;
        _savedAt = initial is null ? DateTime.MinValue : startedAt;
    }

    /// <returns>Что сохранить, или null, если сохранять пока нечего.</returns>
    public LastSession? Next(PlayerState state, DateTime now)
    {
        // Пока идёт восстановление, сайт показывает свою прошлую песню: она не должна затереть сохранённую.
        if (!state.HasTrack || state.Restoring)
            return null;
        var candidate = new LastSession(state.VideoId, state.PlaylistId, state.Position);
        if (!candidate.IsValid || candidate == _saved)
            return null;
        var trackChanged = _saved is null || _saved.VideoId != candidate.VideoId || _saved.PlaylistId != candidate.PlaylistId;
        if (!trackChanged && now - _savedAt < SaveInterval)
            return null;
        _saved = candidate;
        _savedAt = now;
        return candidate;
    }
}
