using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Domain.UserPlans;
using PublicUserPlanReadModel = Beatport2Rss.Api.Application.ReadModels.UserPlans.UserPlanReadModel;

namespace Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;

public interface IUserPlanQueryRepository
{
    Task<IReadOnlyList<UserPlanReadModel>> ListAsync(CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(UserPlanId id, CancellationToken cancellationToken = default);
    IQueryable<PublicUserPlanReadModel> GetVisibleUserPlansAsQueryable();
}
