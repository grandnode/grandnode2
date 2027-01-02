namespace Grand.Data;

/// <summary>
///     A lease lock with one document per held key, whose id is the key: inserting it takes the key, and the
///     database's unique id refuses a second holder. The expiry is kept as UTC ticks, never as a date, because LiteDB
///     reads dates back as local time.
/// </summary>
public abstract class ResourceLockBase(TimeSpan? lease = null, TimeSpan? wait = null) : IResourceLock
{
    protected const string CollectionName = "ResourceLock";
    protected const string OwnerField = "Owner";
    protected const string ExpiresUtcTicksField = "ExpiresUtcTicks";

    //the pause between two tries doubles from the first to the longest one
    private static readonly TimeSpan FirstRetryDelay = TimeSpan.FromMilliseconds(5);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMilliseconds(50);

    private readonly TimeSpan _lease = lease ?? TimeSpan.FromSeconds(30);
    private readonly TimeSpan _wait = wait ?? TimeSpan.FromSeconds(10);

    public async Task<IAsyncDisposable> Acquire(IEnumerable<string> keys,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);

        var owner = Guid.NewGuid().ToString("N");
        var deadline = DateTime.UtcNow + _wait;
        var taken = new List<string>();
        try
        {
            //one order for every caller, so two callers wanting the same keys never wait on each other
            foreach (var key in keys.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                var delay = FirstRetryDelay;
                while (!await TryInsert(key, owner, (DateTime.UtcNow + _lease).Ticks))
                {
                    //a holder whose process died never lets go: once its lease ended, the key is tried again at once
                    if (await DeleteExpired(key, DateTime.UtcNow.Ticks))
                        continue;

                    if (DateTime.UtcNow >= deadline)
                        throw new ResourceLockTimeoutException(key);

                    await Task.Delay(Spread(delay), cancellationToken);
                    delay = delay * 2 < MaxRetryDelay ? delay * 2 : MaxRetryDelay;
                }

                taken.Add(key);
            }
        }
        catch
        {
            await Release(taken, owner);
            throw;
        }

        return new Handle(this, taken, owner);
    }

    /// <summary>
    ///     Inserts the key's document; false when another holder's document is there
    /// </summary>
    protected abstract Task<bool> TryInsert(string key, string owner, long expiresUtcTicks);

    /// <summary>
    ///     Deletes the key's document when its lease ended before <paramref name="nowUtcTicks" />; false when there
    ///     was none to delete
    /// </summary>
    protected abstract Task<bool> DeleteExpired(string key, long nowUtcTicks);

    /// <summary>
    ///     Deletes the key's document only when this owner still holds it: after a lease ran out the key may be held by
    ///     someone else
    /// </summary>
    protected abstract Task Delete(string key, string owner);

    /// <summary>
    ///     A random pause of half to one and a half of <paramref name="delay" />. Waiters that started together would
    ///     otherwise try again together: one takes the key, and it then stands free until they all try again
    /// </summary>
    private static TimeSpan Spread(TimeSpan delay)
    {
        return delay * (0.5 + Random.Shared.NextDouble());
    }

    private async Task Release(IEnumerable<string> keys, string owner)
    {
        foreach (var key in keys)
            await Delete(key, owner);
    }

    private sealed class Handle(ResourceLockBase resourceLock, IList<string> keys, string owner) : IAsyncDisposable
    {
        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                await resourceLock.Release(keys, owner);
        }
    }
}
