using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Common.SharedKernel.Interfaces;

namespace Beatport2Rss.Api.Application.ReadModels.UserPlans;

public sealed class UserPlanReadModel : IPaginable<UserPlanId>
{
    public required UserPlanId Id { get; init; }
    public required UserPlanName Name { get; init; }
    public required int? MaxFeedsPerUser { get; init; }
    public required int? MaxSubscriptionsPerFeed { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}
