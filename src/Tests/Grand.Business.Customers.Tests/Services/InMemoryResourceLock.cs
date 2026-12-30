using Grand.Data;
using System.Collections.Concurrent;

namespace Grand.Business.Customers.Tests.Services;

/// <summary>
///     Holds a key for one caller at a time within the process, as the database lock does across instances
/// </summary>
internal class InMemoryResourceLock : IResourceLock
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _keys = new();

    public async Task<IAsyncDisposable> Acquire(IEnumerable<string> keys, CancellationToken cancellationToken = default)
    {
        var semaphores = keys.Distinct().Order().Select(k => _keys.GetOrAdd(k, _ => new SemaphoreSlim(1, 1))).ToList();
        foreach (var semaphore in semaphores) await semaphore.WaitAsync(cancellationToken);
        return new Handle(semaphores);
    }

    private sealed class Handle(List<SemaphoreSlim> taken) : IAsyncDisposable
    {
        public ValueTask DisposeAsync()
        {
            foreach (var semaphore in taken) semaphore.Release();
            return ValueTask.CompletedTask;
        }
    }
}
