using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using PublicUserPlanReadModel = Beatport2Rss.Api.Application.ReadModels.UserPlans.UserPlanReadModel;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Repositories;

internal sealed class UserPlanQueryRepository(IQueryable<UserPlanQueryModel> plans) :
    QueryRepository<UserPlanQueryModel, UserPlanId>(plans),
    IUserPlanQueryRepository
{
    private readonly IQueryable<UserPlanQueryModel> _plans = plans;

    public async Task<IReadOnlyList<UserPlanReadModel>> ListAsync(CancellationToken cancellationToken = default) =>
        await _plans.OrderBy(plan => plan.Name).ThenBy(plan => plan.Id)
            .Select(plan => new UserPlanReadModel(
                plan.Id, plan.Name.Value, plan.MaxFeedsPerUser, plan.MaxSubscriptionsPerFeed, plan.IsHidden))
            .ToListAsync(cancellationToken);

    public IQueryable<PublicUserPlanReadModel> GetVisibleUserPlansAsQueryable() =>
        _plans
            .Where(plan => !plan.IsHidden)
            .Select(plan => new PublicUserPlanReadModel
            {
                Id = plan.Id,
                Name = plan.Name,
                MaxFeedsPerUser = plan.MaxFeedsPerUser,
                MaxSubscriptionsPerFeed = plan.MaxSubscriptionsPerFeed,
                CreatedAt = plan.CreatedAt
            });
}
