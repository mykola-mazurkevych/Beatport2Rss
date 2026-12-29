using Beatport2Rss.Common.Domain.Interfaces;
using Beatport2Rss.Common.Pagination.Models;
using Beatport2Rss.Common.SharedKernel.Interfaces;

namespace Beatport2Rss.Common.Pagination.Interfaces;

public interface ICursorPageBuilder
{
    Task<CursorPage<TPaginable>> BuildAsync<TPaginable, TId>(
        IQueryable<TPaginable> paginables,
        CursorPaginationParameters pagination,
        CancellationToken cancellationToken = default)
        where TPaginable : class, IPaginable<TId>
        where TId : struct, IId<TId>;
}
