using Beatport2Rss.Common.Redis;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

using StackExchange.Redis;

using Xunit;

namespace Beatport2Rss.Common.DistributedLock.Redis.IntegrationTests;

public sealed class RedisDistributedLockTests : IAsyncLifetime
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
    public async Task Independent_hosts_contend_only_for_the_same_environment_scope_and_resource()
    {
        using var api = CreateHost("test:api:");
        using var builder = CreateHost("test:builder:");
        using var production = CreateHost("production:api:");
        var first = api.Services.GetRequiredService<IDistributedLockProvider>();
        var second = builder.Services.GetRequiredService<IDistributedLockProvider>();
        var isolated = production.Services.GetRequiredService<IDistributedLockProvider>();
        var token = TestContext.Current.CancellationToken;
        var ttl = TimeSpan.FromSeconds(3);
        var firstAttempt = first.AcquireAsync("feed:42", DistributedLockScope.Shared, ttl, token);
        var secondAttempt = second.AcquireAsync("feed:42", DistributedLockScope.Shared, ttl, token);
        var winningAttempt = await Task.WhenAny(firstAttempt, secondAttempt);
        await using var winner = await winningAttempt;
        var losingAttempt = winningAttempt == firstAttempt ? secondAttempt : firstAttempt;
        await Assert.ThrowsAsync<DistributedLockAcquisitionTimeoutException>(() => losingAttempt);

        await using var otherKey = await AcquireAsync(second, "feed:43", ttl);
        await using var otherEnvironment = await AcquireAsync(isolated, "feed:42", ttl);
        await using var localApi = await AcquireAsync(first, "feed:42", ttl, DistributedLockScope.Service);
        await using var localBuilder = await AcquireAsync(second, "feed:42", ttl, DistributedLockScope.Service);
    }

    [Fact]
    public async Task Live_lease_renews_and_disposal_releases_it()
    {
        using var api = CreateHost("test:api:");
        using var builder = CreateHost("test:builder:");
        var first = api.Services.GetRequiredService<IDistributedLockProvider>();
        var second = builder.Services.GetRequiredService<IDistributedLockProvider>();
        var token = TestContext.Current.CancellationToken;
        var ttl = TimeSpan.FromSeconds(2);
        await using (var lease = await AcquireAsync(first, "renew", ttl))
        {
            await Task.Delay(ttl + TimeSpan.FromMilliseconds(100), token);

            await Assert.ThrowsAsync<DistributedLockAcquisitionTimeoutException>(() =>
                second.AcquireAsync("renew", DistributedLockScope.Shared, ttl, token));
            Assert.False(lease.LeaseLost.IsCancellationRequested);
        }

        var database = api.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        Assert.False(await database.KeyExistsAsync(":lock:test:shared:renew"));
        using (await AcquireAsync(second, "renew", ttl))
        {
            Assert.True(await database.KeyExistsAsync(":lock:test:shared:renew"));
        }

        Assert.False(await database.KeyExistsAsync(":lock:test:shared:renew"));
    }

    [Fact]
    public async Task Abandoned_key_expires_and_a_stale_owner_cannot_renew_or_release_the_successor()
    {
        using var host = CreateHost("test:api:");
        var token = TestContext.Current.CancellationToken;
        var database = host.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        const string key = ":lock:test:shared:abandoned";
        RedisValue previousOwner = "abandoned-owner";
        Assert.True(await database.LockTakeAsync(key, previousOwner, TimeSpan.FromMilliseconds(300)));
        await WaitUntilAsync(async () => !await database.KeyExistsAsync(key), token);

        var provider = host.Services.GetRequiredService<IDistributedLockProvider>();
        var ttl = TimeSpan.FromSeconds(2);
        var stale = await AcquireAsync(provider, "abandoned", ttl);
        RedisValue successor = "successor-owner";
        using var allowCallbackToFinish = new ManualResetEventSlim();
        var callbackStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var registration = stale.LeaseLost.Register(
            static state =>
            {
                var (started, finish, cancellationToken) =
                    ((TaskCompletionSource, ManualResetEventSlim, CancellationToken))state!;
                started.SetResult();
                finish.Wait(cancellationToken);
            },
            (callbackStarted, allowCallbackToFinish, token));

        try
        {
            Assert.True(await database.StringSetAsync(key, successor, TimeSpan.FromSeconds(10)));
            await callbackStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), token);
        }
        finally
        {
            try
            {
                await stale.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2), token);
            }
            finally
            {
                allowCallbackToFinish.Set();
            }
        }

        await stale.DisposeAsync();
        Assert.Equal(successor, await database.LockQueryAsync(key));
    }

    [Fact]
    public async Task Cancellation_interrupts_contention()
    {
        using var host = CreateHost("test:api:");
        var provider = host.Services.GetRequiredService<IDistributedLockProvider>();
        var ttl = TimeSpan.FromSeconds(3);
        await using var owner = await AcquireAsync(provider, "cancel", ttl);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var pending = provider.AcquireAsync(
            "cancel", DistributedLockScope.Shared, ttl, cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending);
    }

    [Fact]
    public async Task Outage_surfaces_acquisition_failure_and_signals_lease_loss()
    {
        using var host = CreateHost("test:api:");
        var provider = host.Services.GetRequiredService<IDistributedLockProvider>();
        var database = host.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var token = TestContext.Current.CancellationToken;
        var ttl = TimeSpan.FromSeconds(2);
        await using var lease = await AcquireAsync(provider, "active", ttl);
        await _redis.PauseAsync(token);
        try
        {
            var failure = await Record.ExceptionAsync(() => provider.AcquireAsync(
                "uncertain", DistributedLockScope.Shared, ttl, token));
            Assert.True(failure is TimeoutException or RedisException);
            Assert.IsNotType<DistributedLockAcquisitionTimeoutException>(failure);
            await WaitUntilAsync(() => Task.FromResult(lease.LeaseLost.IsCancellationRequested), token);
        }
        finally
        {
            await _redis.UnpauseAsync(CancellationToken.None);
        }

        const string key = ":lock:test:shared:uncertain";
        await WaitUntilAsync(async () => !await database.KeyExistsAsync(key), token);
        await using var recovered = await AcquireAsync(provider, "uncertain", ttl);
    }

    private static Task<IDistributedLock> AcquireAsync(
        IDistributedLockProvider provider, string resource, TimeSpan ttl, DistributedLockScope scope = DistributedLockScope.Shared) =>
        provider.AcquireAsync(resource, scope, ttl, TestContext.Current.CancellationToken);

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
        builder.Configuration["RedisDistributedLockOptions:AcquisitionTimeout"] = "00:00:02";
        builder.Configuration["RedisDistributedLockOptions:MinLeaseTtl"] = "00:00:00.001";
        builder.Configuration["RedisDistributedLockOptions:MaxLeaseTtl"] = "00:05:00";
        builder.Services.AddBeatport2RssRedis(builder.Configuration).AddRedisDistributedLock(builder.Configuration);
        return builder.Build();
    }
}
