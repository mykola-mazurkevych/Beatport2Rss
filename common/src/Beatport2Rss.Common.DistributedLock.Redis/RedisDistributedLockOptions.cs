namespace Beatport2Rss.Common.DistributedLock.Redis;

public sealed class RedisDistributedLockOptions
{
    public TimeSpan AcquisitionTimeout { get; set; } = TimeSpan.FromSeconds(2);
}
