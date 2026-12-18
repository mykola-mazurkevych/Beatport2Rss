namespace Beatport2Rss.Common.DistributedLock;

public sealed class DistributedLockAcquisitionTimeoutException :
    TimeoutException
{
    public DistributedLockAcquisitionTimeoutException()
    {
    }

    public DistributedLockAcquisitionTimeoutException(string message)
        : base(message)
    {
    }

    public DistributedLockAcquisitionTimeoutException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
