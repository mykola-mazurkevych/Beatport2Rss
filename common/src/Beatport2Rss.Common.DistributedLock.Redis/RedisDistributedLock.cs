using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

using StackExchange.Redis;

namespace Beatport2Rss.Common.DistributedLock.Redis;

[SuppressMessage(
    "Usage",
    "CA2213:Disposable fields should be disposed",
    Justification = "DisposeAsync runs the shared DisposeCoreAsync task which disposes both token sources.")]
internal sealed class RedisDistributedLock : IDistributedLock
{
    private readonly IDatabase _database;
    private readonly RedisKey _key;
    private readonly RedisValue _owner;
    private readonly TimeSpan _leaseTtl;
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationTokenSource _lost = new();
    private readonly Task _renewal;
    private readonly Lazy<Task> _disposal;
    private Task _lossNotification = Task.CompletedTask;

    public RedisDistributedLock(IDatabase database, RedisKey key, RedisValue owner, TimeSpan leaseTtl, long acquiredAt)
    {
        _database = database;
        _key = key;
        _owner = owner;
        _leaseTtl = leaseTtl;
        LeaseLost = _lost.Token;
        _disposal = new Lazy<Task>(DisposeCoreAsync);
        _renewal = RenewAsync(acquiredAt);
    }

    public CancellationToken LeaseLost { get; }

    public ValueTask DisposeAsync() => new(_disposal.Value);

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
            _lossNotification = _lost.CancelAsync();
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
            _ = DisposeLossTokenAsync();
            await _database.LockReleaseAsync(_key, _owner).ConfigureAwait(false);
        }
    }

    private async Task DisposeLossTokenAsync()
    {
        try
        {
            await _lossNotification.ConfigureAwait(false);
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
