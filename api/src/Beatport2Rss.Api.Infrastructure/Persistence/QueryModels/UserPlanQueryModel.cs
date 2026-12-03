using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Common.SharedKernel.Interfaces;

namespace Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;

internal sealed record UserPlanQueryModel(
    UserPlanId Id,
    DateTimeOffset CreatedAt,
    string Name,
    int? MaxFeedsPerUser,
    int? MaxSubscriptionsPerFeed,
    bool IsHidden) : IQueryModel<UserPlanId>;
