namespace Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;

public interface IDatabaseTransaction
{
    Task<T> ExecuteAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken);
}
