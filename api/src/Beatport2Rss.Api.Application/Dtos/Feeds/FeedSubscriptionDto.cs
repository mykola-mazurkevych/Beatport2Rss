using Beatport2Rss.Api.Domain.Countries;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Subscriptions;

namespace Beatport2Rss.Api.Application.Dtos.Feeds;

public sealed record FeedSubscriptionDto(
    SubscriptionId Id,
    SubscriptionType Type,
    SubscriptionName Name,
    Slug Slug,
    Uri BeatportUri,
    Uri ImageUri,
    CountryName? Country,
    DateTimeOffset AddedAt);
