namespace Beatport2Rss.Common.Pagination.Models;

public sealed record OffsetPaginationParameters :
    PaginationParameters
{
    private const int DefaultPageNumber = 1;
    private const int MinPageNumber = 1;

    public OffsetPaginationParameters(int? size, int? pageNumber)
        : base(size) =>
        PageNumber = Math.Max(pageNumber ?? DefaultPageNumber, MinPageNumber);

    public int PageNumber { get; }
}
