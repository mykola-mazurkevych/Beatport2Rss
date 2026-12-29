using Beatport2Rss.Api.Endpoints;
using Beatport2Rss.Common.Pagination.Models;

namespace Beatport2Rss.Api.Extensions;

internal static class PaginationRequestExtensions
{
    extension(CursorPaginationRequest request)
    {
        public CursorPaginationParameters ToParameters() =>
            new(request.Size,
                request.Next,
                request.Previous);
    }

    extension(OffsetPaginationRequest request)
    {
        public OffsetPaginationParameters ToParameters() =>
            new(request.Size,
                request.PageNumber);
    }
}
