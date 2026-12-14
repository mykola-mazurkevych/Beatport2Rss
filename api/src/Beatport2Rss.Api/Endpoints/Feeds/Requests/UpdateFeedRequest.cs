namespace Beatport2Rss.Api.Endpoints.Feeds.Requests;

internal sealed record UpdateFeedRequest(
    string Name,
    string? AuthorName,
    string? Description,
    bool IsActive,
    bool UpdateSlug);
