using System.Diagnostics;
using System.Security.Cryptography;

using Beatport2Rss.Common.Redis;

using Microsoft.Extensions.Options;

using StackExchange.Redis;

namespace Beatport2Rss.Common.DistributedLock.Redis;

internal sealed class RedisDistributedLockProvider(
    IConnectionMultiplexer connection,
    IOptions<RedisOptions> options,
    IOptions<RedisDistributedLockOptions> lockOptions) : IDistributedLockProvider
{
    private const char KeySeparator = ':';

    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MaxTimerDuration = TimeSpan.FromMilliseconds(int.MaxValue);

    public async Task<IDistributedLock> AcquireAsync(
        string resourceKey,
        DistributedLockScope scope,
        TimeSpan leaseTtl,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceKey);
        ArgumentOutOfRangeException.ThrowIfLessThan(leaseTtl, TimeSpan.FromMilliseconds(1));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(leaseTtl, MaxTimerDuration);

        // Redis TTLs are expressed in whole milliseconds.
        leaseTtl = TimeSpan.FromMilliseconds((long)leaseTtl.TotalMilliseconds);
        var key = BuildKey(options.Value.KeyPrefix, scope, resourceKey);
        var acquisitionTimeout = lockOptions.Value.AcquisitionTimeout;
        cancellationToken.ThrowIfCancellationRequested();
        var database = connection.GetDatabase();
        var started = Stopwatch.GetTimestamp();
        var confirmedContention = false;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RedisValue owner = Guid.NewGuid().ToString("N");
            var attemptedAt = Stopwatch.GetTimestamp();
            if (Stopwatch.GetElapsedTime(started, attemptedAt) >= acquisitionTimeout)
            {
                break;
            }

            var acquisition = database.LockTakeAsync(key, owner, leaseTtl);
            try
            {
                var wait = acquisitionTimeout - Stopwatch.GetElapsedTime(started);
                if (wait <= TimeSpan.Zero && !acquisition.IsCompleted)
                {
                    throw new TimeoutException("Redis lock acquisition exceeded its deadline.");
                }

                if (await acquisition.WaitAsync(wait > TimeSpan.Zero ? wait : TimeSpan.Zero, cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (Stopwatch.GetElapsedTime(started) >= acquisitionTimeout ||
                        Stopwatch.GetElapsedTime(attemptedAt) >= leaseTtl)
                    {
                        throw new TimeoutException("Redis replied after the acquisition or lease deadline.");
                    }

                    return new RedisDistributedLock(database, key, owner, leaseTtl, attemptedAt);
                }
            }
            catch (Exception exception) when (exception is OperationCanceledException or TimeoutException or RedisException)
            {
                _ = CleanUpAcquisitionAsync(acquisition, database, key, owner);
                throw;
            }

            confirmedContention = true;
            cancellationToken.ThrowIfCancellationRequested();
            var remaining = acquisitionTimeout - Stopwatch.GetElapsedTime(started);
            if (remaining <= TimeSpan.Zero)
            {
                break;
            }

            var delay = TimeSpan.FromMilliseconds(RandomNumberGenerator.GetInt32(25, 101));
            if (delay >= remaining)
            {
                await Task.Delay(remaining, cancellationToken).ConfigureAwait(false);
                break;
            }

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!confirmedContention)
        {
            throw new TimeoutException("Redis lock acquisition exceeded its deadline before the first attempt.");
        }

        throw new DistributedLockAcquisitionTimeoutException("The lock was not acquired within the configured acquisition timeout.");
    }

    internal static RedisKey BuildKey(string prefix, DistributedLockScope scope, string resourceKey)
    {
        var segments = prefix.Split(KeySeparator);
        return scope switch
        {
            DistributedLockScope.Service => string.Join(KeySeparator, string.Empty, "lock", segments[0], "service", segments[1], resourceKey),
            DistributedLockScope.Shared => string.Join(KeySeparator, string.Empty, "lock", segments[0], "shared", resourceKey),
            _ => throw new ArgumentOutOfRangeException(nameof(scope)),
        };
    }

    private static async Task CleanUpAcquisitionAsync(
        Task<bool> acquisition, IDatabase database, RedisKey key, RedisValue owner)
    {
        try
        {
            if (!await acquisition.WaitAsync(CleanupTimeout).ConfigureAwait(false))
            {
                return;
            }
        }
        catch (Exception exception) when (exception is TimeoutException or RedisException)
        {
            // A failed reply can leave an owner token on the server.
        }

        try
        {
            await database.LockReleaseAsync(key, owner).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is TimeoutException or RedisException)
        {
            // The key expires naturally if Redis cannot confirm cleanup.
        }
    }
}
