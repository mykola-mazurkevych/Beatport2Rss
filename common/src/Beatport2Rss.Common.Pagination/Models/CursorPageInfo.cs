namespace Beatport2Rss.Common.Pagination.Models;

public sealed record CursorPageInfo(
    int Size,
    int ItemsCount,
    int TotalItemsCount,
    string? Next,
    string? Previous) :
    PageInfo(Size, ItemsCount, TotalItemsCount)
{
    public static CursorPageInfo Empty(int size) =>
        new(size,
            ItemsCount: 0,
            TotalItemsCount: 0,
            Next: null,
            Previous: null);
}
