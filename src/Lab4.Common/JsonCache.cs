using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

namespace Lab4.Common;

/// <summary>Result of a cache-aside read: the value and whether it came from the cache.</summary>
public readonly record struct Cached<T>(T Value, bool FromCache);

/// <summary>
/// Cache-aside helper over IDistributedCache (Valkey/Redis in the cloud, memory in unit tests).
/// Values are stored as JSON with a fixed time-to-live.
/// </summary>
public sealed class JsonCache(IDistributedCache cache)
{
    public static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(5);

    public async Task<Cached<T>> GetOrSetAsync<T>(string key, Func<Task<T>> load, CancellationToken ct = default)
    {
        var bytes = await cache.GetAsync(key, ct);
        if (bytes is not null)
            return new Cached<T>(JsonSerializer.Deserialize<T>(bytes)!, true);

        var value = await load();
        if (value is not null)
        {
            await cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(value),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = DefaultTtl }, ct);
        }
        return new Cached<T>(value, false);
    }

    public Task RemoveAsync(string key, CancellationToken ct = default) => cache.RemoveAsync(key, ct);

    public async Task<string> GetStringAsync(string key, CancellationToken ct = default) =>
        await cache.GetStringAsync(key, ct) ?? "0";

    public Task SetStringAsync(string key, string value, CancellationToken ct = default) =>
        cache.SetStringAsync(key, value, ct);
}
