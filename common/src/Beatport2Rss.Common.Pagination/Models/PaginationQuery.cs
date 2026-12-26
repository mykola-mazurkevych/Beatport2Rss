namespace Beatport2Rss.Common.Pagination.Models;

public sealed record PaginationQuery(
    int? Size,
    string? Next,
    string? Previous);
