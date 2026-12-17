namespace Beatport2Rss.Common.DistributedLock;

public interface IDistributedLockProvider
{
    Task<IDistributedLock?> TryAcquireAsync(
        string resourceKey,
        DistributedLockScope scope,
        TimeSpan acquisitionTimeout,
        TimeSpan leaseTtl,
        CancellationToken cancellationToken = default);
}
