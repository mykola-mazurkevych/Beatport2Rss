namespace Beatport2Rss.Common.Pagination.Interfaces.Models;

public interface IPageInfo
{
    int Size { get; }
    int ItemsCount { get; }
    int TotalItemsCount { get; }
    int TotalCount { get; }
}
