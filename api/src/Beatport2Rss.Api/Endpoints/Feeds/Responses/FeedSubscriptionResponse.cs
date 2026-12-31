using Beatport2Rss.Api.Application.Dtos.Feeds;
using Beatport2Rss.Common.Domain.Subscriptions;

namespace Beatport2Rss.Api.Endpoints.Feeds.Responses;

internal sealed record FeedSubscriptionResponse(
    Guid Id,
    SubscriptionType Type,
    string Name,
    string Slug,
    Uri BeatportUri,
    Uri ImageUri,
    string? Country,
    DateTimeOffset AddedAt)
{
    public static FeedSubscriptionResponse Create(FeedSubscriptionDto dto) =>
        new(dto.Id.Value,
            dto.Type,
            dto.Name.Value,
            dto.Slug.Value,
            dto.BeatportUri,
            dto.ImageUri,
            dto.Country?.Value,
            dto.AddedAt);
}
