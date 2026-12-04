using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Seeders;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence.Seeders;

public sealed class UserPlansSeederTests
{
    [Fact]
    public async Task Seed_WhenRunRepeatedly_ShouldInsertBuiltInPlansOnce()
    {
        var options = new DbContextOptionsBuilder<ApiDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var dbContext = new ApiDbContext(options);

        await UserPlansSeeder.SeedAsync(dbContext.UserPlans, TestContext.Current.CancellationToken);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        await UserPlansSeeder.SeedAsync(dbContext.UserPlans, TestContext.Current.CancellationToken);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);
        await UserPlansSeeder.SeedAsync(dbContext.UserPlans, TestContext.Current.CancellationToken);
        await dbContext.SaveChangesAsync(TestContext.Current.CancellationToken);

        var plans = await dbContext.UserPlans.ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, plans.Count);

        var demo = Assert.Single(plans, plan => plan.Id == UserPlanIds.Demo);
        Assert.Equal(UserPlanName.Create("Demo"), demo.Name);
        Assert.Equal(1, demo.MaxFeedsPerUser);
        Assert.Equal(10, demo.MaxSubscriptionsPerFeed);
        Assert.False(demo.IsHidden);

        var hiddenUnlimited = Assert.Single(plans, plan => plan.Id == UserPlanIds.HiddenUnlimited);
        Assert.Equal(UserPlanName.Create("Hidden Unlimited"), hiddenUnlimited.Name);
        Assert.Null(hiddenUnlimited.MaxFeedsPerUser);
        Assert.Null(hiddenUnlimited.MaxSubscriptionsPerFeed);
        Assert.True(hiddenUnlimited.IsHidden);
    }
}
