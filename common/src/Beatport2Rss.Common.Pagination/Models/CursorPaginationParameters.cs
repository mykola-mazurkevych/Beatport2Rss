namespace Beatport2Rss.Common.Pagination.Models;

public sealed record CursorPaginationParameters(
    int? Size,
    string? Next,
    string? Previous);
