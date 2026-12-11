using Grand.Infrastructure.Caching;
using Grand.Infrastructure.Configuration;
using Grand.Infrastructure.Events;
using Grand.Mediator;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Moq;

namespace Grand.Infrastructure.Tests.Caching;

[TestClass]
public class MemoryCacheBaseTests
{
    private CacheConfig _config;
    private Mock<IMediator> _mediatorMock;
    private IMemoryCache? _memoryCache;
    private MemoryCacheBase _service;

    public MemoryCacheBaseTests()
    {
        _config = new CacheConfig { DefaultCacheTimeMinutes = 1 };
        var services = new ServiceCollection();
        services.AddMemoryCache();
        services.AddSingleton(_config);
        var serviceProvider = services.BuildServiceProvider();

        _memoryCache = serviceProvider.GetService<IMemoryCache>();
        _mediatorMock = new Mock<IMediator>();
        Assert.IsNotNull(_memoryCache);
        _service = new MemoryCacheBase(_memoryCache, _mediatorMock.Object, _config);
    }
    [TestMethod]
    public async Task GetAsyncTest()
    {
        var result = await _service.GetAsync("key", () => { return Task.FromResult("test"); });
        Assert.AreEqual("test", result);
    }

    [TestMethod]
    public async Task GetAsyncTest_CacheTimeMinutes()
    {
        var result = await _service.GetAsync("key", () => { return Task.FromResult("test"); }, 1);
        Assert.AreEqual("test", result);
    }

    [TestMethod]
    public async Task RemoveAsyncTest_IsNull()
    {
        await _service.GetAsync("key", () => { return Task.FromResult("test"); }, 1);
        await _service.RemoveAsync("key");
        Assert.IsNotNull(_memoryCache);
        var result = _memoryCache.Get("key");
        Assert.IsNull(result);
    }

    [TestMethod]
    public async Task RemoveAsyncTest_NotNull()
    {
        await _service.GetAsync("key", () => { return Task.FromResult("test"); }, 1);
        await _service.RemoveAsync("key1");
        Assert.IsNotNull(_memoryCache);
        var result = _memoryCache.Get("key");
        Assert.IsNotNull(result);
    }

    [TestMethod]
    public async Task RemoveByPrefixTest()
    {
        await _service.GetAsync("key1", () => { return Task.FromResult("test"); }, 1);
        await _service.GetAsync("key2", () => { return Task.FromResult("test"); }, 1);
        await _service.GetAsync("test", () => { return Task.FromResult("test"); }, 1);
        await _service.RemoveByPrefix("key");
        Assert.IsNotNull(_memoryCache);
        var result = _memoryCache.Get("key1");
        Assert.IsNull(result);
    }

    [TestMethod]
    public async Task ClearTest()
    {
        await _service.GetAsync("key1", () => { return Task.FromResult("test"); }, 1);
        await _service.GetAsync("key2", () => { return Task.FromResult("test"); }, 1);
        await _service.GetAsync("test", () => { return Task.FromResult("test"); }, 1);
        await _service.Clear();
        Assert.IsNotNull(_memoryCache);
        var result = _memoryCache.Get("key1");
        Assert.IsNull(result);
    }

    [TestMethod]
    public async Task SetAsync_Key_NotExist_ShouldSetCacheEntry()
    {
        // Arrange
        var key = "testKey";
        var cacheTime = 60;
        var cacheEntry = "testValue";

        var acquireMock = new Mock<Func<Task<string>>>();
        acquireMock.Setup(a => a.Invoke()).ReturnsAsync(cacheEntry);

        // Act
        var result = await _service.SetAsync(key, acquireMock.Object, cacheTime);

        // Assert
        acquireMock.Verify(a => a.Invoke(), Times.Once);
        Assert.IsNotNull(_memoryCache);
        var cacheResult = _memoryCache.Get(key);
        Assert.IsNotNull(cacheResult);
        Assert.AreEqual(cacheEntry, cacheResult);
    }

    [TestMethod]
    public async Task SetAsync_Key_Exist_ShouldSetCacheEntry()
    {
        // Arrange
        var key = "testKey";
        var cacheTime = 60;
        var cacheEntry = "testValue";

        var acquireMock = new Mock<Func<Task<string>>>();
        acquireMock.Setup(a => a.Invoke()).ReturnsAsync(cacheEntry);
        await _service.GetAsync(key, () => { return Task.FromResult("fakeValue"); }, 1);

        // Act
        var result = await _service.SetAsync(key, acquireMock.Object, cacheTime);

        // Assert
        acquireMock.Verify(a => a.Invoke(), Times.Once);
        Assert.IsNotNull(_memoryCache);
        var cacheResult = _memoryCache.Get(key);
        Assert.IsNotNull(cacheResult);
        Assert.AreEqual(cacheEntry, cacheResult);
    }

    [TestMethod]
    public async Task RemoveAsync_AwaitsTheNotification()
    {
        _mediatorMock
            .Setup(x => x.Publish(It.IsAny<EntityCacheEvent>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("handler failed"));

        //a fire-and-forget Publish would swallow this
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.RemoveAsync("key"));
    }

    [TestMethod]
    public async Task RemoveByPrefix_AwaitsTheNotification()
    {
        _mediatorMock
            .Setup(x => x.Publish(It.IsAny<EntityCacheEvent>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("handler failed"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.RemoveByPrefix("key"));
    }

    /// <summary>
    ///     Guards against disposing the reset token in <see cref="MemoryCacheBase.Clear" />.
    /// </summary>
    /// <remarks>
    ///     A writer reads the token source, then MemoryCache registers an eviction callback on it while
    ///     storing the entry. Disposing the previous source in Clear makes that registration throw
    ///     ObjectDisposedException, and swapping the field first only narrows the window rather than
    ///     closing it. The assertion only fires on an exception actually raised by the race, so this
    ///     cannot fail spuriously - it can only miss.
    /// </remarks>
    [TestMethod]
    [Timeout(60000)]
    [DoNotParallelize]
    public void Clear_WhileEntriesAreBeingWritten_DoesNotThrow()
    {
        Exception? captured = null;
        var stopWriting = false;

        var writer = Task.Run(async () =>
        {
            var i = 0;
            while (!stopWriting)
                try
                {
                    await _service.SetAsync($"race-{i++}", () => Task.FromResult("value"));
                }
                catch (Exception ex)
                {
                    captured ??= ex;
                    return;
                }
        });

        for (var i = 0; i < 5000 && captured == null; i++) _service.Clear(false).GetAwaiter().GetResult();

        stopWriting = true;
        writer.Wait(TimeSpan.FromSeconds(5));

        Assert.IsNull(captured, $"Clear raced a concurrent write: {captured}");
    }

    [TestMethod]
    public async Task Dispose_OneInstance_DoesNotBreakAnotherInstance()
    {
        using var serviceProvider = new ServiceCollection()
            .AddMemoryCache()
            .BuildServiceProvider();
        var firstCache = serviceProvider.GetRequiredService<IMemoryCache>();
        var secondCache = serviceProvider.GetRequiredService<IMemoryCache>();
        var first = new MemoryCacheBase(firstCache, new Mock<IMediator>().Object, _config);
        var second = new MemoryCacheBase(secondCache, new Mock<IMediator>().Object, _config);

        first.Dispose();

        var result = await second.GetAsync("key", () => Task.FromResult("value"));

        Assert.AreEqual("value", result);
    }

    [TestMethod]
    public void Dispose_CalledTwice_DoesNotThrow()
    {
        using var serviceProvider = new ServiceCollection()
            .AddMemoryCache()
            .BuildServiceProvider();
        var cacheManager = new MemoryCacheBase(serviceProvider.GetRequiredService<IMemoryCache>(),
            new Mock<IMediator>().Object, _config);

        cacheManager.Dispose();
        cacheManager.Dispose();
    }

    [TestMethod]
    public async Task GetAsync_MaxEntriesReached_KeepsAtMostMaxEntries()
    {
        var memoryCache = (MemoryCache)MemoryCacheBase.CreateMemoryCache(new CacheConfig { MaxEntries = 2 });
        var cacheManager = new MemoryCacheBase(memoryCache, _mediatorMock.Object, _config);

        for (var i = 0; i < 5; i++)
        {
            var value = await cacheManager.GetAsync($"key{i}", () => Task.FromResult($"value{i}"));
            //an entry over the limit is not kept, but the caller still gets its value
            Assert.AreEqual($"value{i}", value);
        }

        Assert.IsTrue(memoryCache.Count <= 2, $"Cache holds {memoryCache.Count} entries");
    }

    [TestMethod]
    public async Task GetAsync_NoMaxEntries_KeepsEveryEntry()
    {
        var memoryCache = (MemoryCache)MemoryCacheBase.CreateMemoryCache(new CacheConfig { MaxEntries = 0 });
        var cacheManager = new MemoryCacheBase(memoryCache, _mediatorMock.Object, _config);

        for (var i = 0; i < 5; i++)
            await cacheManager.GetAsync($"key{i}", () => Task.FromResult("value"));

        Assert.AreEqual(5, memoryCache.Count);
    }

    [TestMethod]
    public async Task RemoveByPrefix_EntryStoredAgainBeforeOldEvictionCallback_IsRemoved()
    {
        //MemoryCache runs eviction callbacks on the thread pool, so the callback of a removed entry
        //usually runs after the same key has been stored again
        for (var i = 0; i < 50; i++)
        {
            await _service.GetAsync($"race{i}", () => Task.FromResult("old"));
            await _service.RemoveAsync($"race{i}", false);
            await _service.GetAsync($"race{i}", () => Task.FromResult("new"));
        }

        await Task.Delay(500);
        await _service.RemoveByPrefix("race", false);

        Assert.IsNotNull(_memoryCache);
        for (var i = 0; i < 50; i++)
            Assert.IsNull(_memoryCache.Get($"race{i}"), $"race{i} was not removed");
    }

    [TestMethod]
    public async Task GetAsync_ClearWhileAcquiring_DoesNotStoreTheValueReadBeforeIt()
    {
        var acquiring = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var get = _service.GetAsync("key", async () =>
        {
            acquiring.SetResult();
            await release.Task;
            return "stale";
        });

        await acquiring.Task;
        await _service.Clear();
        release.SetResult();

        //the caller still gets its value, but the next one reads it again
        Assert.AreEqual("stale", await get);
        Assert.IsNotNull(_memoryCache);
        Assert.IsFalse(_memoryCache.TryGetValue("key", out _));
        Assert.AreEqual("fresh", await _service.GetAsync("key", () => Task.FromResult("fresh")));
    }

    [TestMethod]
    public async Task SetAsync_ClearWhileAcquiring_DoesNotStoreTheValueReadBeforeIt()
    {
        var acquiring = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var set = _service.SetAsync("key", async () =>
        {
            acquiring.SetResult();
            await release.Task;
            return "stale";
        });

        await acquiring.Task;
        await _service.Clear();
        release.SetResult();

        Assert.AreEqual("stale", await set);
        Assert.IsNotNull(_memoryCache);
        Assert.IsFalse(_memoryCache.TryGetValue("key", out _));
    }

    [TestMethod]
    public async Task GetAsync_RemoveWhileAcquiring_DoesNotStoreTheValueReadBeforeIt()
    {
        var acquiring = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var get = _service.GetAsync("key", async () =>
        {
            acquiring.SetResult();
            await release.Task;
            return "stale";
        });

        await acquiring.Task;
        await _service.RemoveAsync("key", false);
        release.SetResult();

        Assert.AreEqual("stale", await get);
        Assert.IsNotNull(_memoryCache);
        Assert.IsFalse(_memoryCache.TryGetValue("key", out _));
        Assert.AreEqual("fresh", await _service.GetAsync("key", () => Task.FromResult("fresh")));
    }

    [TestMethod]
    public async Task GetAsync_RemoveByPrefixWhileAcquiring_DoesNotStoreTheValueReadBeforeIt()
    {
        var acquiring = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var get = _service.GetAsync("prefix.key", async () =>
        {
            acquiring.SetResult();
            await release.Task;
            return "stale";
        });

        await acquiring.Task;
        await _service.RemoveByPrefix("prefix.", false);
        release.SetResult();

        Assert.AreEqual("stale", await get);
        Assert.IsNotNull(_memoryCache);
        Assert.IsFalse(_memoryCache.TryGetValue("prefix.key", out _));
    }

    [TestMethod]
    public async Task SetAsync_RemoveWhileAcquiring_DoesNotStoreTheValueReadBeforeIt()
    {
        var acquiring = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var set = _service.SetAsync("key", async () =>
        {
            acquiring.SetResult();
            await release.Task;
            return "stale";
        });

        await acquiring.Task;
        await _service.RemoveAsync("key", false);
        release.SetResult();

        Assert.AreEqual("stale", await set);
        Assert.IsNotNull(_memoryCache);
        Assert.IsFalse(_memoryCache.TryGetValue("key", out _));
    }

    [TestMethod]
    public async Task GetAsync_RemoveOfAnotherKeyWhileAcquiring_StoresTheValue()
    {
        var acquiring = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var get = _service.GetAsync("key", async () =>
        {
            acquiring.SetResult();
            await release.Task;
            return "value";
        });

        await acquiring.Task;
        await _service.RemoveAsync("other", false);
        await _service.RemoveByPrefix("other.", false);
        release.SetResult();

        Assert.AreEqual("value", await get);
        Assert.IsNotNull(_memoryCache);
        Assert.AreEqual("value", _memoryCache.Get<string>("key"));
    }

    [TestMethod]
    public async Task GetAsync_RemoveWhileTwoReadsOfTheKey_StoresNeitherValue()
    {
        Assert.IsNotNull(_memoryCache);
        var service = new KeyLockDroppingCache(_memoryCache, _mediatorMock.Object, _config);
        var first = StartRead(service, "key", "stale1");
        await first.acquiring.Task;
        //what the eviction callback of an older entry does while the first read holds the key's semaphore
        service.DropKeyLock("key");
        var second = StartRead(service, "key", "stale2");
        await second.acquiring.Task;

        await service.RemoveAsync("key", false);
        second.release.SetResult();
        Assert.AreEqual("stale2", await second.read);
        first.release.SetResult();
        Assert.AreEqual("stale1", await first.read);

        Assert.IsFalse(_memoryCache.TryGetValue("key", out _));
    }

    [TestMethod]
    public async Task GetAsync_ReadStartedAfterRemoveWhileAnotherReadOfTheKey_StoresTheValue()
    {
        Assert.IsNotNull(_memoryCache);
        var service = new KeyLockDroppingCache(_memoryCache, _mediatorMock.Object, _config);
        var first = StartRead(service, "key", "stale");
        await first.acquiring.Task;
        await service.RemoveAsync("key", false);
        service.DropKeyLock("key");
        var second = StartRead(service, "key", "fresh");
        await second.acquiring.Task;

        first.release.SetResult();
        Assert.AreEqual("stale", await first.read);
        second.release.SetResult();
        Assert.AreEqual("fresh", await second.read);

        Assert.AreEqual("fresh", _memoryCache.Get<string>("key"));
    }

    [TestMethod]
    public void CreateMemoryCache_IsNotTheSharedCache()
    {
        var memoryCache = MemoryCacheBase.CreateMemoryCache(new CacheConfig { MaxEntries = 2 });

        Assert.AreNotSame(_memoryCache, memoryCache);
    }

    private static (Task<string> read, TaskCompletionSource acquiring, TaskCompletionSource release) StartRead(
        MemoryCacheBase service, string key, string value)
    {
        var acquiring = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var read = service.GetAsync(key, async () =>
        {
            acquiring.SetResult();
            await release.Task;
            return value;
        });
        return (read, acquiring, release);
    }

    private class KeyLockDroppingCache(IMemoryCache cache, IMediator mediator, CacheConfig cacheConfig)
        : MemoryCacheBase(cache, mediator, cacheConfig)
    {
        public void DropKeyLock(string key)
        {
            CacheEntries.TryRemove(key, out _);
        }
    }
}