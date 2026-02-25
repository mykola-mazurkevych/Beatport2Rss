namespace Beatport2Rss.WebApi.Endpoints.Feeds.Requests;

internal sealed record CreateFeedRequest(
    string Name,
    bool IsActive);