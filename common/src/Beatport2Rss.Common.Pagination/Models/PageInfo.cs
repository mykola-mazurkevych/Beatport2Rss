namespace Beatport2Rss.Common.Pagination.Models;

public abstract record PageInfo(
    int Size,
    int ItemsCount,
    int TotalItemsCount)
{
    public int TotalCount => (int)Math.Ceiling((double)TotalItemsCount / Size);
}
