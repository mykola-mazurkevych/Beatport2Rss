using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;

namespace Beatport2Rss.Api.Application.Dtos.Subscriptions;

public sealed record SubscriptionPaginableDto(string DisplayName, SubscriptionType Type, BeatportId BeatportId);
