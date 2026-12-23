using Beatport2Rss.Api.Endpoints;
using Beatport2Rss.Common.Pagination;

namespace Beatport2Rss.Api.Extensions;

internal static class PaginationRequestExtensions
{
    extension(PaginationRequest request)
    {
        public PaginationParameters ToPagination() =>
            new(request.Size,
                request.Next,
                request.Previous);
    }
}
