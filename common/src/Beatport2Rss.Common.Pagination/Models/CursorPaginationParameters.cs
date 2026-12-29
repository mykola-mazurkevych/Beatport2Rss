namespace Beatport2Rss.Common.Pagination.Models;

public sealed record CursorPaginationParameters :
    PaginationParameters
{
    public CursorPaginationParameters(int? size, string? next, string? previous)
        : base(size) =>
        (Next, Previous) = (next, previous);

    public string? Next { get; }
    public string? Previous { get; }
}
