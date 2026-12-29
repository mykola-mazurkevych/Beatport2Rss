namespace Beatport2Rss.Api.Endpoints;

internal sealed record OffsetPaginationRequest(
    int? PageNumber,
    int? Size);
