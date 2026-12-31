using Beatport2Rss.Api.Domain.Countries;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;

namespace Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;

internal sealed record FeedSubscriptionQueryModel(
    FeedId FeedId,
    SubscriptionId SubscriptionId,
    UserId UserId,
    Slug FeedSlug,
    DateTimeOffset CreatedAt,
    SubscriptionType Type,
    SubscriptionName Name,
    Slug Slug,
    BeatportId BeatportId,
    BeatportSlug BeatportSlug,
    Uri ImageUri,
    CountryName? Country);
