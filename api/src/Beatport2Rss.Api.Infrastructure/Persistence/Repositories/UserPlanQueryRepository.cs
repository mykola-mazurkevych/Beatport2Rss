using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.UserPlans;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Repositories;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Repositories;

internal sealed class UserPlanQueryRepository(IQueryable<UserPlanQueryModel> plans) :
    QueryRepository<UserPlanQueryModel, UserPlanId>(plans),
    IUserPlanQueryRepository
{
    private readonly IQueryable<UserPlanQueryModel> _plans = plans;

    public IQueryable<UserPlanReadModel> GetVisibleUserPlansAsQueryable() =>
        _plans
            .Where(plan => !plan.IsHidden)
            .Select(plan => new UserPlanReadModel
            {
                Id = plan.Id,
                Name = plan.Name,
                MaxFeedsPerUser = plan.MaxFeedsPerUser,
                MaxSubscriptionsPerFeed = plan.MaxSubscriptionsPerFeed,
                CreatedAt = plan.CreatedAt,
            });
}
