using Beatport2Rss.Common.Pagination.Interfaces.Models;

namespace Beatport2Rss.Common.Pagination.Models;

public sealed record CursorPageInfo(
    int Size,
    int ItemsCount,
    int TotalItemsCount,
    string? Next,
    string? Previous) :
    IPageInfo
{
    public int TotalCount => (int)Math.Ceiling((double)TotalItemsCount / Size);

    public static CursorPageInfo Empty(int size) =>
        new(size,
            ItemsCount: 0,
            TotalItemsCount: 0,
            Next: null,
            Previous: null);
}
