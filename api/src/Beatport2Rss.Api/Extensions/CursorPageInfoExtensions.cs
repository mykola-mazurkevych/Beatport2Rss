using System.Globalization;

using Beatport2Rss.Api.Constants;
using Beatport2Rss.Common.Pagination.Models;

namespace Beatport2Rss.Api.Extensions;

internal static class CursorPageInfoExtensions
{
    extension(CursorPageInfo pageInfo)
    {
        public void ToHeaders(HttpContext context)
        {
            context.Response.Headers[ResponseHeaderNames.PageSize] = pageInfo.Size.ToString(CultureInfo.InvariantCulture);

            context.Response.Headers[ResponseHeaderNames.PageTotalCount] = pageInfo.TotalCount.ToString(CultureInfo.InvariantCulture);

            context.Response.Headers[ResponseHeaderNames.PageItemsCount] = pageInfo.ItemsCount.ToString(CultureInfo.InvariantCulture);
            context.Response.Headers[ResponseHeaderNames.PageTotalItemsCount] = pageInfo.TotalItemsCount.ToString(CultureInfo.InvariantCulture);

            context.Response.Headers[ResponseHeaderNames.PageNext] = pageInfo.Next;
            context.Response.Headers[ResponseHeaderNames.PagePrevious] = pageInfo.Previous;
        }
    }
}
