using Beatport2Rss.Api.Domain.UserPlans;

using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Seeders;

internal static class UserPlansSeeder
{
    public static void Seed(DbSet<UserPlan> dbSet)
    {
        var existingPlanIds = dbSet
            .Select(plan => plan.Id)
            .ToHashSet();
        var plansToSeed = GetPlansToSeed(existingPlanIds);

        dbSet.AddRange(plansToSeed);
    }

    public static async Task SeedAsync(
        DbSet<UserPlan> dbSet,
        CancellationToken cancellationToken = default)
    {
        var existingPlanIds = await dbSet
            .Select(plan => plan.Id)
            .ToHashSetAsync(cancellationToken);
        var plansToSeed = GetPlansToSeed(existingPlanIds);

        await dbSet.AddRangeAsync(plansToSeed, cancellationToken);
    }

    private static List<UserPlan> GetPlansToSeed(HashSet<UserPlanId> existingPlanIds)
    {
        var createdAt = DateTimeOffset.UtcNow;
        UserPlan[] plans =
        [
            UserPlan.Create(
                UserPlanIds.Demo,
                createdAt,
                UserPlanName.Create("Demo"),
                maxFeedsPerUser: 1,
                maxSubscriptionsPerFeed: 10,
                isHidden: false),
            UserPlan.Create(
                UserPlanIds.HiddenUnlimited,
                createdAt,
                UserPlanName.Create("Hidden Unlimited"),
                maxFeedsPerUser: null,
                maxSubscriptionsPerFeed: null,
                isHidden: true),
        ];

        return plans
            .Where(plan => !existingPlanIds.Contains(plan.Id))
            .ToList();
    }
}
