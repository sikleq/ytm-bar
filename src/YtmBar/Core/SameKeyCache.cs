namespace YtmBar.Core;

/// <summary>Значение для последнего ключа: живёт, пока ключ тот же. Без защиты от потоков: вызовы идут по одному.</summary>
public sealed class SameKeyCache<TKey, TValue>
    where TKey : notnull
    where TValue : class
{
    private TKey? _key;
    private TValue? _value;

    public TValue Get(TKey key, Func<TKey, TValue> create)
    {
        if (_value is null || !EqualityComparer<TKey>.Default.Equals(_key, key))
        {
            _value = create(key);
            _key = key;
        }
        return _value;
    }

    public void Reset() => _value = null;
}
