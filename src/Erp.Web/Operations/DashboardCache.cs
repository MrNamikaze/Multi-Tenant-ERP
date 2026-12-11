using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json;
using Erp.Web.Models;
using Microsoft.Extensions.Caching.Distributed;
using StackExchange.Redis;

namespace Erp.Web.Operations;

// Only aggregate dashboard values are cached. Permissions and operational writes always use PostgreSQL.
public sealed class DashboardCache(IDistributedCache cache, ILogger<DashboardCache> logger)
{
    public const string MeterName = "Erp.Operations";
    private static readonly Meter Meter = new(MeterName);
    private static readonly Counter<long> Requests = Meter.CreateCounter<long>("erp.cache.requests");
    private static readonly Histogram<double> Loads = Meter.CreateHistogram<double>("erp.dashboard.load.duration", "s");
    private readonly SemaphoreSlim[] gates = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(1)).ToArray();

    public async Task<CompanyOverview> GetAsync(Guid tenant, DateOnly from, DateOnly to,
        Func<Task<CompanyOverview>> load, CancellationToken ct)
    {
        var key = $"dashboard:v1:{tenant:N}:{from:yyyyMMdd}:{to:yyyyMMdd}";
        var gate = gates[(uint)StringComparer.Ordinal.GetHashCode(key) % gates.Length];
        await gate.WaitAsync(ct);
        try
        {
            try
            {
                var json = await cache.GetStringAsync(key, ct);
                if (json is not null && JsonSerializer.Deserialize<CompanyOverview>(json) is { } cached)
                {
                    Requests.Add(1, new KeyValuePair<string, object?>("result", "hit"));
                    return cached;
                }
            }
            catch (Exception ex) when (ex is RedisException or JsonException)
            {
                Requests.Add(1, new KeyValuePair<string, object?>("result", "error"));
                logger.LogWarning("Dashboard cache read unavailable ({ErrorType}); querying PostgreSQL.", ex.GetType().Name);
            }
            Requests.Add(1, new KeyValuePair<string, object?>("result", "miss"));
            var watch = Stopwatch.StartNew();
            CompanyOverview value;
            try { value = await load(); }
            finally { Loads.Record(watch.Elapsed.TotalSeconds); }
            try
            {
                await cache.SetStringAsync(key, JsonSerializer.Serialize(value),
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(15) }, ct);
            }
            catch (RedisException ex)
            {
                Requests.Add(1, new KeyValuePair<string, object?>("result", "error"));
                logger.LogWarning("Dashboard cache write unavailable ({ErrorType}).", ex.GetType().Name);
            }
            return value;
        }
        finally { gate.Release(); }
    }
}
