using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using XY.CO2NET;
using XY.CO2NET.Cache;

namespace XY.CO2NETTests;

/// <summary>使用进程内缓存验证缓存索引和本地锁在同步、异步调用时的一致性。</summary>
[TestClass]
[DoNotParallelize]
public class LocalCacheTests
{
    private static LocalObjectCacheStrategy _cache = null!;
    private string _previousNamespace = null!;

    /// <summary>通过实际依赖注入入口创建本地缓存，创建后恢复全局服务集合。</summary>
    [ClassInitialize]
    public static void InitializeCache(TestContext context)
    {
        var previous = XYDI.GlobalServiceCollection;
        try
        {
            XYDI.GlobalServiceCollection = new ServiceCollection().AddMemoryCache();
            _cache = LocalObjectCacheStrategy.Instance;
        }
        finally
        {
            XYDI.GlobalServiceCollection = previous;
        }
    }

    /// <summary>每个用例使用独立命名空间，避免把其他测试的缓存项计入结果。</summary>
    [TestInitialize]
    public void UseTestNamespace()
    {
        _previousNamespace = Config.XYSetting.DefaultCacheNamespace;
        Config.DefaultCacheNamespace = Guid.NewGuid().ToString("N");
    }

    /// <summary>仅移除当前测试的记录和索引，并恢复原有命名空间。</summary>
    [TestCleanup]
    public void RestoreNamespace()
    {
        try
        {
            foreach (var key in _cache.GetAll().Keys)
            {
                _cache.RemoveFromCache(key, isFullKey: true);
            }
            LocalObjectCacheHelper.LocalObjectCache.Remove(LocalObjectCacheHelper.GetKeyStoreKey(_cache));
        }
        finally
        {
            Config.DefaultCacheNamespace = _previousNamespace;
        }
    }

    /// <summary>过期项不能作为空值保留在枚举结果中，也不能继续计数。</summary>
    [TestMethod]
    public void ExpiredEntryIsExcludedFromEnumerationAndCount()
    {
        _cache.Set("expired", 1, TimeSpan.FromTicks(1));
        _cache.Set("active", 2);
        Assert.IsTrue(SpinWait.SpinUntil(() => !_cache.CheckExisted("expired"), TimeSpan.FromSeconds(2)));

        Assert.AreEqual(1L, _cache.GetCount());
        var data = _cache.GetAll();
        Assert.AreEqual(1, data.Count);
        Assert.AreEqual(2, data[_cache.GetFinalKey("active")]);
    }

    /// <summary>底层内存缓存独立淘汰条目后，以完整键重新写入不能生成重复索引。</summary>
    [TestMethod]
    public async Task ReinsertAfterEvictionUsesOneIndexEntry()
    {
        var fullKey = _cache.GetFinalKey("entry");
        _cache.Set("entry", 1);
        LocalObjectCacheHelper.LocalObjectCache.Remove(fullKey);
        await _cache.SetAsync(fullKey, 2, isFullKey: true);

        Assert.AreEqual(1L, await _cache.GetCountAsync());
        Assert.AreEqual(2, (await _cache.GetAllAsync())[fullKey]);
        await _cache.RemoveFromCacheAsync(fullKey, isFullKey: true);
        Assert.AreEqual(0L, _cache.GetCount());
    }

    /// <summary>并行写入、枚举及删除独立条目时，最终索引应与实际缓存一致。</summary>
    [TestMethod]
    public void ParallelWritesAndEnumerationRetainEveryLiveEntry()
    {
        Parallel.For(0, 128, i =>
        {
            var key = i.ToString();
            _cache.Set(key, i);
            _cache.GetAll();
            if (i % 2 == 0)
            {
                _cache.RemoveFromCache(key);
            }
        });

        var data = _cache.GetAll();
        Assert.AreEqual(64L, _cache.GetCount());
        Assert.AreEqual(64, data.Count);
        for (var i = 1; i < 128; i += 2)
        {
            Assert.AreEqual(i, data[_cache.GetFinalKey(i.ToString())]);
        }
    }

    /// <summary>等待者不能占住调用线程，否则调用方要等到重试耗尽才有机会释放锁。</summary>
    [TestMethod, Timeout(5000)]
    public async Task WaitingForLocalLockAllowsCallerToReleaseIt()
    {
        var key = Guid.NewGuid().ToString("N");
        using var owner = _cache.BeginCacheLock("resource", key, retryCount: 1);
        var pending = _cache.BeginCacheLockAsync("resource", key, retryCount: 20, retryDelay: TimeSpan.FromMilliseconds(30));
        owner.UnLock();
        using var next = await pending;
        Assert.IsTrue(next.LockSuccessful);
    }

    /// <summary>已销毁的锁不能重新取得资源，否则后续 Dispose 不会再执行释放。</summary>
    [TestMethod]
    public void DisposedHandleCannotAcquireAgain()
    {
        var key = Guid.NewGuid().ToString("N");
        var handle = _cache.BeginCacheLock("resource", key, retryCount: 1);
        handle.Dispose();
        Assert.ThrowsException<ObjectDisposedException>(() => handle.Lock());
        using var next = _cache.BeginCacheLock("resource", key, retryCount: 1);
        Assert.IsTrue(next.LockSuccessful);
    }

    /// <summary>旧锁手动释放后再被清理，不得释放下一位持有者的锁。</summary>
    [TestMethod]
    public async Task DisposingOldHandleKeepsNewOwnerLocked()
    {
        var key = Guid.NewGuid().ToString("N");
        using var first = _cache.BeginCacheLock("resource", key, retryCount: 1);
        Assert.IsTrue(first.LockSuccessful);
        await first.UnLockAsync();
        using var second = await _cache.BeginCacheLockAsync("resource", key, retryCount: 1);
        Assert.IsTrue(second.LockSuccessful);

        first.Dispose();
        using var blocked = _cache.BeginCacheLock("resource", key, retryCount: 1);
        Assert.IsFalse(blocked.LockSuccessful);
        second.UnLock();
        using var next = _cache.BeginCacheLock("resource", key, retryCount: 1);
        Assert.IsTrue(next.LockSuccessful);
    }
}
