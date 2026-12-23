using Beatport2Rss.Api.Endpoints;
using Beatport2Rss.Common.Pagination.Models;

namespace Beatport2Rss.Api.Extensions;

internal static class PaginationRequestExtensions
{
    extension(PaginationRequest request)
    {
        public PaginationQuery ToPaginationQuery() =>
            new(request.Size,
                request.Next,
                request.Previous);
    }
}
