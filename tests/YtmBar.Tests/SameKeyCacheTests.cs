using YtmBar.Core;

namespace YtmBar.Tests;

public sealed class SameKeyCacheTests
{
    private int _created;
    private readonly SameKeyCache<int, object> _cache = new();

    private object Create(int key)
    {
        _created++;
        return new object();
    }

    // Обход панели раз в секунду: новый объект панели на каждый обход оставлял память (замер 02.11.2026).
    [Fact]
    public void SameKey_CreatesOnce()
    {
        var first = _cache.Get(1, Create);
        for (var i = 0; i < 100; i++)
            Assert.Same(first, _cache.Get(1, Create));
        Assert.Equal(1, _created);
    }

    // Проводник перезапустился: у панели новое окно.
    [Fact]
    public void NewKey_CreatesAgain()
    {
        var first = _cache.Get(1, Create);
        Assert.NotSame(first, _cache.Get(2, Create));
        Assert.Equal(2, _created);
    }

    [Fact]
    public void Reset_CreatesAgainForSameKey()
    {
        var first = _cache.Get(1, Create);
        _cache.Reset();
        Assert.NotSame(first, _cache.Get(1, Create));
    }

    [Fact]
    public void FailedCreate_IsNotRemembered()
    {
        Assert.Throws<InvalidOperationException>(() => _cache.Get(1, _ => throw new InvalidOperationException()));
        _cache.Get(1, Create);
        Assert.Equal(1, _created);
    }
}
