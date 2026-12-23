using Beatport2Rss.Common.Domain.Interfaces;
using Beatport2Rss.Common.SharedKernel.Interfaces;

namespace Beatport2Rss.Common.Pagination;

public interface IPageBuilder
{
    Task<Page<TPaginable>> BuildAsync<TPaginable, TId>(
        IQueryable<TPaginable> paginables,
        PaginationParameters pagination,
        CancellationToken cancellationToken = default)
        where TPaginable : class, IPaginable<TId>
        where TId : struct, IId<TId>;
}
