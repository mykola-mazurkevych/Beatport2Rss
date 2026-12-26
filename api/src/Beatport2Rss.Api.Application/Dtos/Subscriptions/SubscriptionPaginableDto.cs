using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;

namespace Beatport2Rss.Api.Application.Dtos.Subscriptions;

public sealed record SubscriptionPaginableDto(
    string Name,
    SubscriptionType Type,
    BeatportId BeatportId);
