namespace Beatport2Rss.Common.DistributedLock;

public interface IDistributedLock :
    IDisposable, IAsyncDisposable
{
    CancellationToken LeaseLost { get; }
}
