namespace Beatport2Rss.Common.DistributedLock;

public interface IDistributedLockProvider
{
    Task<IDistributedLock> AcquireAsync(
        string resourceKey,
        DistributedLockScope scope,
        TimeSpan leaseTtl,
        CancellationToken cancellationToken = default);
}
