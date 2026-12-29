using Beatport2Rss.Common.Pagination.Interfaces.Models;

namespace Beatport2Rss.Common.Pagination.Models;

public sealed record OffsetPageInfo(
    int PageNumber,
    int Size,
    int ItemsCount,
    int TotalItemsCount) :
    IPageInfo
{
    public int TotalCount => (int)Math.Ceiling((double)TotalItemsCount / Size);
}
