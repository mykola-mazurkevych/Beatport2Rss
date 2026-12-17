using Beatport2Rss.Common.DistributedLock.Redis;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;

using StackExchange.Redis;

using Xunit;

namespace Beatport2Rss.Common.Redis.IntegrationTests;

public sealed partial class RedisCacheTests : IAsyncLifetime
{
    private const int RedisPort = 6379;
    private const string Password = "test-only-redis-password";

    private readonly IContainer _redis = new ContainerBuilder("redis:8.4.10-alpine")
        .WithPortBinding(RedisPort, assignRandomHostPort: true)
        .WithCommand("redis-server", "--requirepass", Password)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(
            "sh", "-ec", $"REDISCLI_AUTH={Password} redis-cli --raw ping | grep -qx PONG"))
        .Build();

    public async ValueTask InitializeAsync() => await _redis.StartAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync() => await _redis.DisposeAsync();

    [Fact]
    public async Task Independent_hosts_share_entries_and_isolate_other_prefixes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var writerHost = CreateHost("test:web:");
        using var readerHost = CreateHost("test:web:");
        using var isolatedHost = CreateHost("test:other:");
        await writerHost.StartAsync(cancellationToken);
        await readerHost.StartAsync(cancellationToken);
        await isolatedHost.StartAsync(cancellationToken);
        var writer = writerHost.Services.GetRequiredService<IDistributedCache>();
        var reader = readerHost.Services.GetRequiredService<IDistributedCache>();
        var isolated = isolatedHost.Services.GetRequiredService<IDistributedCache>();
        var key = Guid.NewGuid().ToString("N");

        await writer.SetStringAsync(key, "shared", cancellationToken);
        await isolated.SetStringAsync(key, "isolated", cancellationToken);
        Assert.Equal("shared", await reader.GetStringAsync(key, cancellationToken));

        await reader.RemoveAsync(key, cancellationToken);
        Assert.Null(await writer.GetAsync(key, cancellationToken));
        Assert.Equal("isolated", await isolated.GetStringAsync(key, cancellationToken));
    }

    [Fact]
    public async Task Absolute_expiration_removes_entries_and_refresh_renews_sliding_expiration()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = CreateHost("test:expiry:");
        await host.StartAsync(cancellationToken);
        var cache = host.Services.GetRequiredService<IDistributedCache>();
        var database = host.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();

        await cache.SetStringAsync(
            key: "absolute",
            value: "value",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(2) },
            cancellationToken);
        await WaitUntilAsync(async () => await cache.GetAsync("absolute", cancellationToken) is null, cancellationToken);

        await cache.SetStringAsync(
            key: "sliding",
            value: "value",
            new DistributedCacheEntryOptions { SlidingExpiration = TimeSpan.FromSeconds(30) },
            cancellationToken);
        Assert.True(await database.KeyExpireAsync("test:expiry:sliding", TimeSpan.FromSeconds(10)));
        await cache.RefreshAsync("sliding", cancellationToken);
        Assert.True(await database.KeyTimeToLiveAsync("test:expiry:sliding") > TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Health_and_cache_recover_after_redis_becomes_responsive_again()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var host = CreateHost("test:health:");
        await host.StartAsync(cancellationToken);
        var health = host.Services.GetRequiredService<HealthCheckService>();
        var cache = host.Services.GetRequiredService<IDistributedCache>();
        Assert.Equal(HealthStatus.Healthy, (await health.CheckHealthAsync(cancellationToken)).Status);
        Assert.Null(await cache.GetAsync("missing", cancellationToken));

        // Pausing keeps the Docker-assigned host port stable while Redis is unavailable.
        await _redis.PauseAsync(cancellationToken);
        try
        {
            Assert.Equal(HealthStatus.Unhealthy, (await health.CheckHealthAsync(cancellationToken)).Status);
            var failure = await Record.ExceptionAsync(() => cache.GetAsync("missing", cancellationToken));
            Assert.True(failure is RedisException or RedisTimeoutException);
        }
        finally
        {
            await _redis.UnpauseAsync(CancellationToken.None);
        }

        await WaitUntilAsync(
            async () => (await health.CheckHealthAsync(cancellationToken)).Status == HealthStatus.Healthy, cancellationToken);
        await cache.SetStringAsync("recovered", "value", cancellationToken);
        Assert.Equal("value", await cache.GetStringAsync("recovered", cancellationToken));
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(200));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        while (!await condition())
        {
            await timer.WaitForNextTickAsync(timeout.Token);
        }
    }

    private IHost CreateHost(string prefix)
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration["RedisOptions:Host"] = _redis.Hostname;
        builder.Configuration["RedisOptions:Port"] = _redis.GetMappedPublicPort(RedisPort).ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        builder.Configuration["RedisOptions:Password"] = Password;
        builder.Configuration["RedisOptions:KeyPrefix"] = prefix;
        builder.Services.AddBeatport2RssRedis(builder.Configuration).AddRedisDistributedLock();
        return builder.Build();
    }
}
