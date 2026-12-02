using Beatport2Rss.Api.Domain.UserPlans;

namespace Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;

public interface IUserPlanRepository
{
    Task<IReadOnlyList<UserPlan>> ListAsync(CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(UserPlanId id, CancellationToken cancellationToken = default);
}
