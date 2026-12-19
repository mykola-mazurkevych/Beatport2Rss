namespace Beatport2Rss.Web.Application;

public interface ISessionCoordinator
{
    ValueTask<IAsyncDisposable> AcquireAsync(string key, CancellationToken cancellationToken);
}
