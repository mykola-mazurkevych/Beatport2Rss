using Beatport2Rss.Api.Endpoints;
using Beatport2Rss.Common.Pagination.Models;

namespace Beatport2Rss.Api.Extensions;

internal static class CursorPaginationRequestExtensions
{
    extension(CursorPaginationRequest request)
    {
        public CursorPaginationParameters ToParameters() =>
            new(request.Size,
                request.Next,
                request.Previous);
    }
}
