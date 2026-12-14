namespace Beatport2Rss.Api.Endpoints.Feeds.Requests;

internal sealed record CreateFeedRequest(
    string Name,
    string? AuthorName,
    string? Description,
    bool IsActive);
