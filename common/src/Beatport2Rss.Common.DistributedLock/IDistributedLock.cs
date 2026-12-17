namespace Beatport2Rss.Common.DistributedLock;

public interface IDistributedLock : IAsyncDisposable
{
    CancellationToken LeaseLost { get; }
}
