using Beatport2Rss.Api.Application.Dtos.Subscriptions;
using Beatport2Rss.Common.Domain.Subscriptions;

namespace Beatport2Rss.Api.Endpoints.Subscriptions.Responses;

internal sealed record SubscriptionPaginableResponse(
    string Name,
    SubscriptionType Type,
    int BeatportId)
{
    public static SubscriptionPaginableResponse Create(SubscriptionPaginableDto dto) =>
        new(dto.Name, dto.Type, dto.BeatportId.Value);
}
