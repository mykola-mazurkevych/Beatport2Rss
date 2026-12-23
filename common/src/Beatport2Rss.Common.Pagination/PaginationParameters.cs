namespace Beatport2Rss.Common.Pagination;

public sealed record PaginationParameters(
    int? Size,
    string? Next,
    string? Previous);
