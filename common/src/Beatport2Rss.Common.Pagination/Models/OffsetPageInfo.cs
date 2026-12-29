namespace Beatport2Rss.Common.Pagination.Models;

public sealed record OffsetPageInfo(
    int PageNumber,
    int Size,
    int ItemsCount,
    int TotalItemsCount) :
    PageInfo(Size, ItemsCount, TotalItemsCount);
