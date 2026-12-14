using Beatport2Rss.Api.Application.ReadModels.UserPlans;

namespace Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;

public interface IUserPlanQueryRepository
{
    IQueryable<UserPlanReadModel> GetVisibleUserPlansAsQueryable();
}
