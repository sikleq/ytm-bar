namespace YtmBar.Core;

/// <summary>Какую кнопку нажать на сайте, чтобы вернуть отметку текущей песни.</summary>
public enum LikeButton
{
    Like,
    Dislike,
}

public enum TrackActionKind
{
    Like,
    Dislike,
    /// <summary>Отметку сняли: «нравится» или «не нравится» стало «без отметки».</summary>
    RemoveLike,
    /// <summary>Песню переключили, не дослушав (кнопкой, дизлайком, выбором другой песни).</summary>
    Switched,
}

/// <summary>Одно действие с песней в истории.</summary>
public sealed record TrackAction(
    int Id,
    DateTime At,
    string VideoId,
    string PlaylistId,
    string Title,
    string Artist,
    string Artwork,
    TrackActionKind Kind,
    LikeStatus Before,
    bool Undone = false);

/// <summary>Что сделать, чтобы отменить действие.</summary>
public abstract record UndoStep;

/// <summary>Вернуть песне отметку <paramref name="Target"/>; <paramref name="IsCurrent"/> — песня сейчас играет.</summary>
/// <param name="ReturnToPlaylist">Отменён дизлайк, а сайт уже переключил песню: включить её снова из этой очереди.</param>
public sealed record SetLikeStep(string VideoId, LikeStatus Target, bool IsCurrent, string? ReturnToPlaylist = null) : UndoStep;

/// <summary>Снова включить переключённую песню.</summary>
public sealed record ReplayStep(string VideoId, string PlaylistId) : UndoStep;

/// <summary>
/// История последних 100 действий с песнями: отметки «нравится/не нравится» и переключения недослушанных песен.
/// Живёт до перезапуска приложения. Смотрит на состояние плеера, поэтому видит действия, сделанные где угодно:
/// в виджете, во всплывающем окне или на самом сайте. Любое действие можно отменить, даже у песни,
/// которая уже не играет; Ctrl+Z отменяет последнее неотменённое.
/// </summary>
public sealed class TrackHistory
{
    public const int Limit = 100;
    // Песню, у которой до конца осталось меньше этого, считаем дослушанной, а не переключённой.
    private const int EndSlackSeconds = 5;

    private readonly LinkedList<TrackAction> _items = new();
    private PlayerState? _last;
    private LikeStatus _like = LikeStatus.Unknown;
    private (string VideoId, LikeStatus Target, DateTime At)? _undoing;
    // Ждём, пока отмена дойдёт до кнопки сайта. Дольше — отметка так и не пришла, и следующий ручной клик по той же
    // кнопке не должен пропасть из истории (аудит 31.10.2026).
    private static readonly TimeSpan UndoSettle = TimeSpan.FromSeconds(5);
    private int _nextId = 1;
    // Последняя отмена: сайт отвечает на неё позже и может отказать.
    private static readonly TimeSpan UndoAnswer = TimeSpan.FromSeconds(30);
    private (int Id, string VideoId, DateTime At)? _undone;

    /// <summary>История изменилась: добавилось действие или какое-то отменено.</summary>
    public event EventHandler? Changed;

    /// <summary>Сначала новые.</summary>
    public IReadOnlyList<TrackAction> Items => _items.Reverse().ToList();

    public void Observe(PlayerState state, DateTime now)
    {
        if (!state.HasTrack)
            return;
        if (_last is { } last && last.VideoId != state.VideoId)
        {
            // Дизлайк сам переключает песню: это одно действие, его отмена и вернёт песню.
            // Трек сменился на свой клип или обратно: песня та же, это не переключение.
            if (_like != LikeStatus.Dislike && !SeenSong.Of(last).IsSame(state) && last.Playing && last.Duration > 0 && last.Position < last.Duration - EndSlackSeconds)
                Push(last, TrackActionKind.Switched, _like, now);
            _like = LikeStatus.Unknown;
            _undoing = null;
        }
        _last = state;
        if (_undoing is { } stale && now - stale.At > UndoSettle)
            _undoing = null;
        // После смены песни на кнопке ещё отметка прошлой: её исчезновение попадало в историю как снятие, а отмена ставила
        // чужую отметку новой песне (02.11.2026).
        if (!state.LikeSettled || state.Like == LikeStatus.Unknown || state.Like == _like)
            return;
        var before = _like;
        _like = state.Like;
        if (before == LikeStatus.Unknown)
            return; // первое известное состояние песни, а не изменение
        // Изменение, которое сделала сама отмена, в историю не попадает.
        if (_undoing is { } u && u.VideoId == state.VideoId && u.Target == state.Like)
        {
            _undoing = null;
            return;
        }
        var kind = state.Like switch
        {
            LikeStatus.Like => TrackActionKind.Like,
            LikeStatus.Dislike => TrackActionKind.Dislike,
            _ => TrackActionKind.RemoveLike,
        };
        Push(state, kind, before, now);
    }

    /// <summary>Отменить действие; null — его нет или оно уже отменено.</summary>
    public UndoStep? Undo(int id, PlayerState current) => Undo(id, current, DateTime.Now);

    public UndoStep? Undo(int id, PlayerState current, DateTime now)
    {
        var node = _items.Last;
        while (node is not null && node.Value.Id != id)
            node = node.Previous;
        if (node is null || node.Value.Undone)
            return null;
        var action = node.Value;
        node.Value = action with { Undone = true };
        _undone = (action.Id, action.VideoId, now);
        Changed?.Invoke(this, EventArgs.Empty);
        if (action.Kind == TrackActionKind.Switched)
            return new ReplayStep(action.VideoId, action.PlaylistId);
        var isCurrent = current.VideoId == action.VideoId;
        if (isCurrent)
            _undoing = (action.VideoId, action.Before, now);
        var returnTo = action.Kind == TrackActionKind.Dislike && !isCurrent ? action.PlaylistId : null;
        return new SetLikeStep(action.VideoId, action.Before, isCurrent, returnTo);
    }

    /// <summary>Сайт не принял отметку, которую ставила отмена: действие снова можно отменить.</summary>
    public void UndoFailed(string videoId, DateTime now)
    {
        if (_undone is not { } undone || undone.VideoId != videoId || now - undone.At > UndoAnswer)
            return;
        _undone = null;
        _undoing = null;
        for (var node = _items.Last; node is not null; node = node.Previous)
        {
            if (node.Value.Id != undone.Id)
                continue;
            node.Value = node.Value with { Undone = false };
            Changed?.Invoke(this, EventArgs.Empty);
            return;
        }
    }

    /// <summary>Ctrl+Z: отменить последнее неотменённое действие.</summary>
    public UndoStep? UndoLatest(PlayerState current) =>
        _items.Reverse().FirstOrDefault(a => !a.Undone) is { } latest ? Undo(latest.Id, current) : null;

    /// <summary>
    /// Какую кнопку сайта нажать, чтобы у текущей песни стала отметка <paramref name="target"/>. Кнопки сайта —
    /// переключатели: нажатие на активную снимает отметку. null — нажимать нечего.
    /// </summary>
    public static LikeButton? ButtonFor(LikeStatus target, LikeStatus current) => target switch
    {
        _ when target == current => null,
        LikeStatus.Like => LikeButton.Like,
        LikeStatus.Dislike => LikeButton.Dislike,
        _ => current switch
        {
            LikeStatus.Like => LikeButton.Like,
            LikeStatus.Dislike => LikeButton.Dislike,
            _ => null,
        },
    };

    private void Push(PlayerState track, TrackActionKind kind, LikeStatus before, DateTime now)
    {
        _items.AddLast(new TrackAction(_nextId++, now, track.VideoId, track.PlaylistId, track.Title, track.Artist,
            track.Artwork, kind, before));
        if (_items.Count > Limit)
            _items.RemoveFirst();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
