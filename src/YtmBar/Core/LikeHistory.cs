namespace YtmBar.Core;

/// <summary>Какую кнопку нажать на сайте, чтобы вернуть отметку песни.</summary>
public enum LikeButton
{
    Like,
    Dislike,
}

/// <summary>
/// История отметок «нравится/не нравится» для Ctrl+Z. Смотрит на состояние плеера, поэтому видит изменения,
/// сделанные где угодно: в виджете, во всплывающем окне или на самом сайте.
/// Отменить можно только у песни, которая играет сейчас: кнопки лайка на сайте есть только у неё.
/// </summary>
public sealed class LikeHistory
{
    public const int Limit = 20;

    private sealed record Change(string VideoId, LikeStatus Before);

    private readonly LinkedList<Change> _changes = new();
    private string _video = "";
    private LikeStatus _like = LikeStatus.Unknown;
    private (string VideoId, LikeStatus Target)? _undoing;

    public int Count => _changes.Count;

    public void Observe(PlayerState state)
    {
        if (!state.HasTrack || state.Like == LikeStatus.Unknown)
            return;
        if (state.VideoId != _video)
        {
            _video = state.VideoId;
            _like = state.Like;
            return;
        }
        if (state.Like == _like)
            return;
        // Изменение, которое сделала сама отмена, в историю не попадает.
        if (_undoing is { } u && u.VideoId == state.VideoId && u.Target == state.Like)
            _undoing = null;
        else
            Push(new Change(state.VideoId, _like));
        _like = state.Like;
    }

    /// <summary>Что нажать, чтобы отменить последнее изменение текущей песни; null — отменять нечего.</summary>
    public LikeButton? Undo(PlayerState current)
    {
        if (_changes.Last is not { } last || last.Value.VideoId != current.VideoId || current.Like == LikeStatus.Unknown)
            return null;
        _changes.RemoveLast();
        var target = last.Value.Before;
        if (target == current.Like)
            return null;
        _undoing = (current.VideoId, target);
        // Кнопки сайта — переключатели: нажатие на активную снимает отметку.
        return target switch
        {
            LikeStatus.Like => LikeButton.Like,
            LikeStatus.Dislike => LikeButton.Dislike,
            _ => current.Like == LikeStatus.Like ? LikeButton.Like : LikeButton.Dislike,
        };
    }

    private void Push(Change change)
    {
        _changes.AddLast(change);
        if (_changes.Count > Limit)
            _changes.RemoveFirst();
    }
}
