using Beatport2Rss.Api.Domain.Countries;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.SharedKernel.Interfaces;

namespace Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;

internal sealed record SubscriptionQueryModel(
    SubscriptionId Id,
    DateTimeOffset CreatedAt,
    SubscriptionType Type,
    SubscriptionName Name,
    Slug Slug,
    BeatportId BeatportId,
    BeatportSlug BeatportSlug,
    Uri ImageUri,
    CountryName? Country,
    int SubscribersCount) :
    IQueryModel<SubscriptionId>
{
    public HashSet<SubscriptionTagQueryModel> Tags { get; init; } = [];
}
