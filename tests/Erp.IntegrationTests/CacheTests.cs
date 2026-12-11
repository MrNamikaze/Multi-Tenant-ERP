using DotNet.Testcontainers.Builders;
using Erp.Web.Models;
using Erp.Web.Operations;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

namespace Erp.IntegrationTests;

public class CacheTests
{
    [Fact]
    public async Task RedisCoalescesLoadsIsolatesCompaniesExpiresAndFallsBack()
    {
        await using var redis = new ContainerBuilder("redis:7.4-alpine")
            .WithPortBinding(6379, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(6379)).Build();
        await redis.StartAsync();
        var connection = $"{redis.Hostname}:{redis.GetMappedPublicPort(6379)},abortConnect=false,connectTimeout=500,asyncTimeout=500,connectRetry=0";
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddStackExchangeRedisCache(o => { o.Configuration = connection; o.InstanceName = "erp:"; });
        await using var provider = services.BuildServiceProvider();
        var cache = new DashboardCache(provider.GetRequiredService<IDistributedCache>(), NullLogger<DashboardCache>.Instance);
        var health = new CacheHealthCheck(provider.GetRequiredService<IDistributedCache>());
        var north = Guid.NewGuid();
        var south = Guid.NewGuid();
        var date = new DateOnly(2026, 12, 11);
        var calls = 0;
        async Task<CompanyOverview> Load()
        {
            Interlocked.Increment(ref calls);
            await Task.Delay(20);
            return new(date, date, 1, 100, 0, 0, 1, 100, 1, 0);
        }
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => cache.GetAsync(north, date, date, Load, default)));
        Assert.Equal(1, calls);
        await cache.GetAsync(south, date, date, Load, default);
        await cache.GetAsync(north, date.AddDays(-1), date, Load, default);
        Assert.Equal(3, calls);
        Assert.Equal(HealthStatus.Healthy, (await health.CheckHealthAsync(new())).Status);
        using var multiplexer = await ConnectionMultiplexer.ConnectAsync(connection);
        var key = $"erp:dashboard:v1:{north:N}:{date:yyyyMMdd}:{date:yyyyMMdd}";
        var ttl = await multiplexer.GetDatabase().KeyTimeToLiveAsync(key);
        Assert.True(ttl > TimeSpan.Zero && ttl <= TimeSpan.FromSeconds(15));
        await multiplexer.GetDatabase().KeyExpireAsync(key, TimeSpan.Zero);
        await cache.GetAsync(north, date, date, Load, default);
        Assert.Equal(4, calls);
        await multiplexer.GetDatabase().StringSetAsync(key, "broken-json");
        await cache.GetAsync(north, date, date, Load, default);
        Assert.Equal(5, calls);
        await redis.StopAsync();
        var fallback = await cache.GetAsync(north, date, date, Load, default);
        Assert.Equal(100, fallback.InvoiceValue);
        Assert.Equal(6, calls);
        Assert.Equal(HealthStatus.Degraded, (await health.CheckHealthAsync(new())).Status);
    }
}
