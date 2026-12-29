namespace Beatport2Rss.Api.Endpoints;

internal sealed record CursorPaginationRequest(
    int? Size,
    string? Next,
    string? Previous);
