using System.Text.Json;
using Beatport2Rss.Api.Application.Querying.Paging;
using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Extensions;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Api.Infrastructure.Services.Querying.Paging;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence.Repositories;

public sealed class AdminRepositoriesTests
{
    [Fact]
    public async Task Users_CanFilterAndPageInBothDirections()
    {
        var options = new DbContextOptionsBuilder<ApiDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApiDbContext(options);
        var time = DateTimeOffset.UtcNow;
        var users = Enumerable.Range(1, 3).Select(i => User.Create(
            UserId.Create(Guid.NewGuid()), time.AddMinutes(i), EmailAddress.Create($"user{i}@example.com"),
            PasswordHash.Create("hash"), null, null, UserStatus.Pending, null, UserPlanIds.Demo)).ToArray();
        db.Users.AddRange(users);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var repository = new UserQueryRepository(db.UserQueryModels, db.Users);
        var json = new JsonSerializerOptions();
        json.Configure();
        var builder = new PageBuilder(new CursorEncoder(Microsoft.Extensions.Options.Options.Create(json)));
        var token = TestContext.Current.CancellationToken;

        var page1 = await builder.BuildAsync<UserPaginableReadModel, UserId>(repository.GetUsersAsQueryable(null), new Pagination(2, null, null), token);
        var page2 = await builder.BuildAsync<UserPaginableReadModel, UserId>(repository.GetUsersAsQueryable(null), new Pagination(2, page1.Info.Next, null), token);
        var previous = await builder.BuildAsync<UserPaginableReadModel, UserId>(repository.GetUsersAsQueryable(null), new Pagination(2, null, page2.Info.Previous), token);

        Assert.Equal(3, page1.Info.TotalItemsCount);
        Assert.Equal(users.Take(2).Select(x => x.Id), page1.Dtos.Select(x => x.Id));
        Assert.Equal(users.Skip(2).Select(x => x.Id), page2.Dtos.Select(x => x.Id));
        Assert.Equal(page1.Dtos.Select(x => x.Id), previous.Dtos.Select(x => x.Id));
    }

    [Fact]
    public void Users_FilterUsesEscapedCaseInsensitivePostgresComparison()
    {
        var options = new DbContextOptionsBuilder<ApiDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused").Options;
        using var db = new ApiDbContext(options);
        var repository = new UserQueryRepository(db.UserQueryModels, db.Users);

        var sql = repository.GetUsersAsQueryable(EmailAddress.Create("User_%@Example.com")).ToQueryString();

        Assert.Contains("ILIKE", sql, StringComparison.Ordinal);
        Assert.Contains("User\\_\\%@Example.com", sql, StringComparison.Ordinal);
        Assert.Contains("ESCAPE", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Plans_ListIncludesHiddenAndExistingIds()
    {
        var options = new DbContextOptionsBuilder<ApiDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApiDbContext(options);
        db.UserPlans.Add(UserPlan.Create(UserPlanIds.HiddenUnlimited, DateTimeOffset.UtcNow, "Hidden", null, null, true));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var repository = new UserPlanRepository(db.UserPlans);
        Assert.True((await repository.ListAsync(TestContext.Current.CancellationToken)).Single().IsHidden);
        Assert.True(await repository.ExistsAsync(UserPlanIds.HiddenUnlimited, TestContext.Current.CancellationToken));
        Assert.False(await repository.ExistsAsync(UserPlanIds.Demo, TestContext.Current.CancellationToken));
    }
}
