using System.Diagnostics;

using StackExchange.Redis;

namespace Beatport2Rss.Common.DistributedLock.Redis;

internal sealed class RedisDistributedLock :
    IDistributedLock
{
    private readonly IDatabase _database;
    private readonly RedisKey _key;
    private readonly RedisValue _owner;
    private readonly TimeSpan _leaseTtl;
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationTokenSource _lost = new();
    private readonly Task _renewal;
    private readonly Lock _disposalLock = new();
    private Task? _disposal;

    public RedisDistributedLock(IDatabase database, RedisKey key, RedisValue owner, TimeSpan leaseTtl, long acquiredAt)
    {
        _database = database;
        _key = key;
        _owner = owner;
        _leaseTtl = leaseTtl;
        LeaseLost = _lost.Token;
        _renewal = RenewAsync(acquiredAt);
    }

    public CancellationToken LeaseLost { get; }

    public void Dispose() => Dispose(disposing: true);

    public ValueTask DisposeAsync()
    {
        lock (_disposalLock)
        {
            return new ValueTask(_disposal ??= DisposeCoreAsync());
        }
    }

    private async Task RenewAsync(long renewedAt)
    {
        var interval = _leaseTtl / 3;
        try
        {
            while (true)
            {
                var delay = interval - Stopwatch.GetElapsedTime(renewedAt);
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, _stop.Token).ConfigureAwait(false);
                }

                _stop.Token.ThrowIfCancellationRequested();
                var attemptedAt = Stopwatch.GetTimestamp();
                var remaining = _leaseTtl - Stopwatch.GetElapsedTime(renewedAt);
                if (remaining <= TimeSpan.Zero ||
                    !await _database.LockExtendAsync(_key, _owner, _leaseTtl)
                        .WaitAsync(remaining, _stop.Token).ConfigureAwait(false) ||
                    Stopwatch.GetElapsedTime(renewedAt) >= _leaseTtl)
                {
                    break;
                }

                renewedAt = attemptedAt;
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
            return;
        }
        catch (Exception exception) when (exception is TimeoutException or RedisException)
        {
            // Ownership is no longer confirmed.
        }

        if (!_stop.IsCancellationRequested)
        {
            _ = NotifyLeaseLostAsync();
        }
    }

    private async Task DisposeCoreAsync()
    {
        try
        {
            await _stop.CancelAsync().ConfigureAwait(false);
            await _renewal.ConfigureAwait(false);
        }
        finally
        {
            _stop.Dispose();
            if (!LeaseLost.IsCancellationRequested)
            {
                _lost.Dispose();
            }

            await _database.LockReleaseAsync(_key, _owner).ConfigureAwait(false);
        }
    }

    private void Dispose(bool disposing)
    {
        if (disposing)
        {
            DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private async Task NotifyLeaseLostAsync()
    {
        try
        {
            await _lost.CancelAsync().ConfigureAwait(false);
        }
        catch (AggregateException)
        {
            // Caller callbacks cannot prevent Redis cleanup.
        }
        finally
        {
            _lost.Dispose();
        }
    }
}
