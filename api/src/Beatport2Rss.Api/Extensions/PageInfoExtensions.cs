using System.Globalization;

using Beatport2Rss.Api.Constants;
using Beatport2Rss.Common.Pagination.Interfaces.Models;
using Beatport2Rss.Common.Pagination.Models;

namespace Beatport2Rss.Api.Extensions;

internal static class PageInfoExtensions
{
    extension(CursorPageInfo pageInfo)
    {
        public void ToHeaders(IHeaderDictionary headers)
        {
            (pageInfo as IPageInfo).ToHeaders(headers);
            headers[ResponseHeaderNames.PageNext] = pageInfo.Next;
            headers[ResponseHeaderNames.PagePrevious] = pageInfo.Previous;
        }
    }

    extension(OffsetPageInfo pageInfo)
    {
        public void ToHeaders(IHeaderDictionary headers)
        {
            (pageInfo as IPageInfo).ToHeaders(headers);
            headers[ResponseHeaderNames.PageNumber] = pageInfo.PageNumber.ToString(CultureInfo.InvariantCulture);
        }
    }

    extension(IPageInfo pageInfo)
    {
        private void ToHeaders(IHeaderDictionary headers)
        {
            headers[ResponseHeaderNames.PageSize] = pageInfo.Size.ToString(CultureInfo.InvariantCulture);
            headers[ResponseHeaderNames.PageTotalCount] = pageInfo.TotalCount.ToString(CultureInfo.InvariantCulture);
            headers[ResponseHeaderNames.PageItemsCount] = pageInfo.ItemsCount.ToString(CultureInfo.InvariantCulture);
            headers[ResponseHeaderNames.PageTotalItemsCount] = pageInfo.TotalItemsCount.ToString(CultureInfo.InvariantCulture);
        }
    }
}
