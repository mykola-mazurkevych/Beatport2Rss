using System.Linq.Expressions;

namespace Beatport2Rss.Api.Application.Interfaces.Querying.Search;

public interface ISearchBuilder
{
    IQueryable<T> Apply<T>(
        IQueryable<T> source,
        string? search,
        params Expression<Func<T, object?>>[] fields);
}
