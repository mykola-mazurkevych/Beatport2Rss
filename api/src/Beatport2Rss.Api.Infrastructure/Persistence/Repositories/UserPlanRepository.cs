using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.UserPlans;
using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Repositories;

internal sealed class UserPlanRepository(DbSet<UserPlan> plans) : IUserPlanRepository
{
    public async Task<IReadOnlyList<UserPlan>> ListAsync(CancellationToken cancellationToken = default) =>
        await plans.AsNoTracking().OrderBy(plan => plan.Name).ThenBy(plan => plan.Id).ToListAsync(cancellationToken);

    public Task<bool> ExistsAsync(UserPlanId id, CancellationToken cancellationToken = default) =>
        plans.AnyAsync(plan => plan.Id == id, cancellationToken);
}
