using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;

using Microsoft.Extensions.Options;

using StackExchange.Redis;

namespace Beatport2Rss.Common.DistributedLock.Redis;

internal sealed class RedisDistributedLockProvider(
    IConnectionMultiplexer connection,
    IOptions<RedisDistributedLockOptions> redisDistributedLockOptions) :
    IDistributedLockProvider
{
    private const char KeySeparator = ':';

    private static readonly TimeSpan CleanupTimeout = TimeSpan.FromSeconds(2);
    private static readonly TextInfo TextInfo = CultureInfo.InvariantCulture.TextInfo;

    private readonly RedisDistributedLockOptions _redisDistributedLockOptions = redisDistributedLockOptions.Value;

    public async Task<IDistributedLock> AcquireAsync(
        string resourceKey,
        DistributedLockScope scope,
        TimeSpan leaseTtl,
        CancellationToken cancellationToken = default)
    {
        leaseTtl = TimeSpan.FromTicks(leaseTtl.Ticks / TimeSpan.TicksPerMillisecond * TimeSpan.TicksPerMillisecond);
        if (leaseTtl < _redisDistributedLockOptions.MinLeaseTtl || leaseTtl > _redisDistributedLockOptions.MaxLeaseTtl)
        {
            throw new ArgumentOutOfRangeException(nameof(leaseTtl), leaseTtl, "Lease TTL is outside the configured range.");
        }

        var key = string.Join(KeySeparator, "lock", TextInfo.ToLower(scope.ToString()), resourceKey);
        var acquisitionTimeout = _redisDistributedLockOptions.AcquisitionTimeout;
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

                var timeout = wait > TimeSpan.Zero
                    ? TimeSpan.FromMilliseconds(Math.Ceiling(wait.TotalMilliseconds))
                    : TimeSpan.Zero;
                if (await acquisition.WaitAsync(timeout, cancellationToken).ConfigureAwait(false))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return Stopwatch.GetElapsedTime(started) < acquisitionTimeout && Stopwatch.GetElapsedTime(attemptedAt) < leaseTtl
                        ? (IDistributedLock)new RedisDistributedLock(database, key, owner, leaseTtl, attemptedAt)
                        : throw new TimeoutException("Redis replied after the acquisition or lease deadline.");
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
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)), cancellationToken).ConfigureAwait(false);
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

    private static async Task CleanUpAcquisitionAsync(Task<bool> acquisition, IDatabase database, RedisKey key, RedisValue owner)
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
