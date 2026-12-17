using System.Diagnostics;

using Beatport2Rss.Common.DistributedLock;
using Beatport2Rss.Common.DistributedLock.Redis;

using Microsoft.Extensions.DependencyInjection;

using StackExchange.Redis;

using Xunit;

namespace Beatport2Rss.Common.Redis.IntegrationTests;

public sealed partial class RedisCacheTests
{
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
        await using var lease = await AcquireAsync(first, "renew", ttl);
        await Task.Delay(ttl + TimeSpan.FromMilliseconds(100), token);

        await Assert.ThrowsAsync<DistributedLockAcquisitionTimeoutException>(() =>
            second.AcquireAsync("renew", DistributedLockScope.Shared, ttl, token));
        Assert.False(lease.LeaseLost.IsCancellationRequested);

        await lease.DisposeAsync();
        await using var successor = await AcquireAsync(second, "renew", ttl);
    }

    [Fact]
    public async Task Abandoned_key_expires_and_a_stale_owner_cannot_renew_or_release_the_successor()
    {
        using var host = CreateHost("test:api:");
        var token = TestContext.Current.CancellationToken;
        var database = host.Services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var key = RedisDistributedLockProvider.BuildKey("test:api:", DistributedLockScope.Shared, "abandoned");
        RedisValue previousOwner = "abandoned-owner";
        Assert.True(await database.LockTakeAsync(key, previousOwner, TimeSpan.FromMilliseconds(300)));
        await WaitUntilAsync(async () => !await database.KeyExistsAsync(key), token);

        var provider = host.Services.GetRequiredService<IDistributedLockProvider>();
        var ttl = TimeSpan.FromSeconds(2);
        await using var successor = await AcquireAsync(provider, "abandoned", ttl);
        var owner = await database.LockQueryAsync(key);
        await using var stale = new RedisDistributedLock(database, key, previousOwner, ttl, Stopwatch.GetTimestamp());
        await WaitUntilAsync(() => Task.FromResult(stale.LeaseLost.IsCancellationRequested), token);
        await stale.DisposeAsync();

        Assert.Equal(owner, await database.LockQueryAsync(key));
        Assert.False(successor.LeaseLost.IsCancellationRequested);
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

        var key = RedisDistributedLockProvider.BuildKey("test:api:", DistributedLockScope.Shared, "uncertain");
        await WaitUntilAsync(async () => !await database.KeyExistsAsync(key), token);
        await using var recovered = await AcquireAsync(provider, "uncertain", ttl);
    }

    private static Task<IDistributedLock> AcquireAsync(
        IDistributedLockProvider provider, string resource, TimeSpan ttl, DistributedLockScope scope = DistributedLockScope.Shared) =>
        provider.AcquireAsync(resource, scope, ttl, TestContext.Current.CancellationToken);
}
