using Beatport2Rss.Api.Domain.UserPlans;

namespace Beatport2Rss.Api.Application.ReadModels.Users;

public sealed record UserPlanReadModel(
    UserPlanId Id,
    string Name,
    int? MaxFeedsPerUser,
    int? MaxSubscriptionsPerFeed,
    bool IsHidden);
