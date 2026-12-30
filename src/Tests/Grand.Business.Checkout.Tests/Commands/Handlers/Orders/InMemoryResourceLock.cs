using Grand.Data;
using System.Collections.Concurrent;

namespace Grand.Business.Checkout.Tests.Commands.Handlers.Orders;

/// <summary>
///     Holds a key for one caller at a time within the process, as the database lock does across instances
/// </summary>
internal class InMemoryResourceLock : IResourceLock
{
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _keys = new();

    public async Task<IAsyncDisposable> Acquire(IEnumerable<string> keys, CancellationToken cancellationToken = default)
    {
        var taken = new List<SemaphoreSlim>();
        try
        {
            //the same order for every caller, as the database lock does
            foreach (var key in keys.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                var semaphore = _keys.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
                await semaphore.WaitAsync(cancellationToken);
                taken.Add(semaphore);
            }
        }
        catch
        {
            foreach (var semaphore in taken) semaphore.Release();
            throw;
        }

        return new Handle(taken);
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
