using Beatport2Rss.Api.Application.Dtos.UserPlans;

namespace Beatport2Rss.Api.Endpoints.UserPlans.Responses;

public sealed record UserPlanPaginableResponse(
    Guid Id,
    string Name,
    int? MaxFeedsPerUser,
    int? MaxSubscriptionsPerFeed)
{
    public static UserPlanPaginableResponse Create(UserPlanPaginableDto dto) =>
        new(dto.Id.Value,
            dto.Name.Value,
            dto.MaxFeedsPerUser,
            dto.MaxSubscriptionsPerFeed);
}
