using Beatport2Rss.Api.Domain.UserPlans;

namespace Beatport2Rss.Api.Application.Dtos.UserPlans;

public sealed record UserPlanPaginableDto(
    UserPlanId Id,
    UserPlanName Name,
    int? MaxFeedsPerUser,
    int? MaxSubscriptionsPerFeed);
