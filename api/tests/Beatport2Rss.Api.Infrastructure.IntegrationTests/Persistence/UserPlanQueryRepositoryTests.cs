using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Application.ReadModels.UserPlans;
using Beatport2Rss.Api.Application.Querying.Paging;
using Beatport2Rss.Api.Infrastructure.Extensions;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Api.Infrastructure.Services.Querying.Paging;
using Beatport2Rss.Common.Domain.Exceptions;
using Beatport2Rss.Common.EntityFrameworkCore.Extensions;
using Beatport2Rss.Common.Testing;
using EFPagination;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql;
using System.Text.Json;
using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence;

public sealed class UserPlanQueryRepositoryTests
{
    [Fact]
    public async Task ListVisible_ExcludesHiddenPlansAndPreservesLimits()
    {
        var options = new DbContextOptionsBuilder<ApiDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ApiDbContext(options);
        var createdAt = DateTimeOffset.UtcNow;
        db.UserPlanQueryModels.AddRange(
            new UserPlanQueryModel(UserPlanIds.Demo, UserPlanName.Create("Demo"), 1, 10, false, createdAt),
            new UserPlanQueryModel(UserPlanId.Create(Guid.NewGuid()), UserPlanName.Create("Another"), null, null, false, createdAt.AddMinutes(1)),
            new UserPlanQueryModel(UserPlanIds.HiddenUnlimited, UserPlanName.Create("Hidden"), null, null, true, createdAt));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var plans = await new UserPlanQueryRepository(db.UserPlanQueryModels.AsNoTracking())
            .GetVisibleUserPlansAsQueryable().OrderBy(plan => plan.CreatedAt).ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, plans.Count);
        var plan = plans[0];
        Assert.Equal(UserPlanIds.Demo, plan.Id);
        Assert.Equal(UserPlanName.Create("Demo"), plan.Name);
        Assert.Equal(1, plan.MaxFeedsPerUser);
        Assert.Equal(10, plan.MaxSubscriptionsPerFeed);
        Assert.Equal(createdAt, plan.CreatedAt);
        Assert.Equal(UserPlanName.Create("Another"), plans[1].Name);
        Assert.Null(plans[1].MaxFeedsPerUser);
        Assert.Null(plans[1].MaxSubscriptionsPerFeed);
    }

    [Fact]
    public async Task VisiblePlans_CanBePagedInBothDirections()
    {
        var options = new DbContextOptionsBuilder<ApiDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        await using var db = new ApiDbContext(options);
        var createdAt = DateTimeOffset.UtcNow;
        db.UserPlanQueryModels.AddRange(
            new UserPlanQueryModel(UserPlanIds.Demo, UserPlanName.Create("First"), 1, 10, false, createdAt),
            new UserPlanQueryModel(UserPlanId.Create(Guid.Parse("019ad8de-73e0-7000-8000-000000000003")), UserPlanName.Create("Second"), null, null, false, createdAt),
            new UserPlanQueryModel(UserPlanIds.HiddenUnlimited, UserPlanName.Create("Hidden"), null, null, true, createdAt));
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var jsonOptions = new JsonSerializerOptions();
        jsonOptions.Configure();
        var pageBuilder = new PageBuilder(new CursorEncoder(Microsoft.Extensions.Options.Options.Create(jsonOptions)));
        var query = new UserPlanQueryRepository(db.UserPlanQueryModels.AsNoTracking()).GetVisibleUserPlansAsQueryable();
        var token = TestContext.Current.CancellationToken;
        var first = await pageBuilder.BuildAsync<UserPlanReadModel, UserPlanId>(query, new Pagination(1, null, null), token);
        var second = await pageBuilder.BuildAsync<UserPlanReadModel, UserPlanId>(query, new Pagination(1, first.Info.Next, null), token);
        var previous = await pageBuilder.BuildAsync<UserPlanReadModel, UserPlanId>(query, new Pagination(1, null, second.Info.Previous), token);

        Assert.Equal("First", Assert.Single(first.Dtos).Name.Value);
        Assert.NotNull(first.Info.Next);
        Assert.Equal("Second", Assert.Single(second.Dtos).Name.Value);
        Assert.NotNull(second.Info.Previous);
        Assert.Null(second.Info.Next);
        Assert.Equal("First", Assert.Single(previous.Dtos).Name.Value);
        Assert.Equal(2, first.Info.TotalItemsCount);
    }

    [Fact]
    public void QueryModel_UsesPlansViewAndConvertsNames()
    {
        var options = new DbContextOptionsBuilder<ApiDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused")
            .Options;
        using var db = new ApiDbContext(options);
        var sql = new UserPlanQueryRepository(db.UserPlanQueryModels.AsNoTracking())
            .GetVisibleUserPlansAsQueryable().OrderBy(plan => plan.CreatedAt).ThenBy(plan => plan.Id).Take(1).ToQueryString();

        Assert.Contains("api.\"vwUserPlans\"", sql, StringComparison.Ordinal);
        Assert.Contains("\"IsHidden\"", sql, StringComparison.Ordinal);
        Assert.Contains("\"CreatedAt\"", sql, StringComparison.Ordinal);
        var plans = new UserPlanQueryRepository(db.UserPlanQueryModels.AsNoTracking()).GetVisibleUserPlansAsQueryable();
        var definition = PaginationQuery.Build<UserPlanReadModel>(builder => builder.Ascending(plan => plan.CreatedAt).Ascending(plan => plan.Id));
        var reference = new UserPlanReadModel
        {
            Id = UserPlanIds.Demo,
            Name = UserPlanName.Create("Demo"),
            MaxFeedsPerUser = 1,
            MaxSubscriptionsPerFeed = 10,
            CreatedAt = DateTimeOffset.UtcNow
        };
        var nextPageSql = plans.Paginate(definition, PaginationDirection.Forward, reference).Query.Take(1).ToQueryString();
        var previousPageSql = plans.Paginate(definition, PaginationDirection.Backward, reference).Query.Take(1).ToQueryString();
        var lookupSql = plans.Where(plan => plan.Id.Equals(reference.Id)).ToQueryString();
        Assert.Contains("WHERE", nextPageSql, StringComparison.Ordinal);
        Assert.Contains("WHERE", previousPageSql, StringComparison.Ordinal);
        Assert.Contains("WHERE", lookupSql, StringComparison.Ordinal);
        var nameProperty = db.Model.FindEntityType(typeof(UserPlanQueryModel))!.FindProperty(nameof(UserPlanQueryModel.Name))!;
        Assert.Equal(typeof(string), nameProperty.GetTypeMapping().Converter!.ProviderClrType);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void UserPlanName_RejectsEmptyValues(string? value) =>
        Assert.Throws<InvalidValueObjectValueException>(() => UserPlanName.Create(value));

    [Fact]
    public void UserPlanName_EnforcesLengthAndCaseInsensitiveEquality()
    {
        Assert.Throws<InvalidValueObjectValueException>(() => UserPlanName.Create(new string('x', UserPlanName.MaxLength + 1)));
        Assert.Equal(UserPlanName.Create("Demo"), UserPlanName.Create("demo"));
        Assert.Equal(UserPlanName.MaxLength, UserPlanName.Create(new string('x', UserPlanName.MaxLength)).Value.Length);
    }
}

[Collection("PostgreSQL")]
public sealed class UserPlanPostgresPagingTests(PostgresFixture postgres)
{
    private static readonly string[] s_allPlanNames = ["First", "Hidden", "Same", "Same", "Second"];

    [Fact]
    public async Task VisiblePlans_ArePagedThroughView()
    {
        var connection = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Database = $"user_plan_paging_test_{Guid.NewGuid():N}",
            Pooling = false
        };
        var options = new DbContextOptionsBuilder<ApiDbContext>().UseNpgsql(connection.ConnectionString).Options;
        await using var db = new ApiDbContext(options);
        var token = TestContext.Current.CancellationToken;
        await db.Database.EnsureCreatedAsync(token);
        try
        {
            var migrationBuilder = new MigrationBuilder("Npgsql.EntityFrameworkCore.PostgreSQL");
            migrationBuilder.CreateView<ApiDbContext>("vwUserPlans");
            var createView = Assert.IsType<SqlOperation>(Assert.Single(migrationBuilder.Operations)).Sql;
            await db.Database.ExecuteSqlRawAsync(createView, token);

            var createdAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            db.UserPlans.AddRange(
                UserPlan.Create(UserPlanIds.Demo, createdAt, UserPlanName.Create("First"), 1, 10, false),
                UserPlan.Create(UserPlanId.Create(Guid.Parse("019ad8de-73e0-7000-8000-000000000003")), createdAt, UserPlanName.Create("Second"), null, null, false),
                UserPlan.Create(UserPlanIds.HiddenUnlimited, createdAt, UserPlanName.Create("Hidden"), null, null, true));
            await db.SaveChangesAsync(token);

            var jsonOptions = new JsonSerializerOptions();
            jsonOptions.Configure();
            var builder = new PageBuilder(new CursorEncoder(Microsoft.Extensions.Options.Options.Create(jsonOptions)));
            var repository = new UserPlanQueryRepository(db.UserPlanQueryModels.AsNoTracking());
            var query = repository.GetVisibleUserPlansAsQueryable();
            var first = await builder.BuildAsync<UserPlanReadModel, UserPlanId>(query, new Pagination(1, null, null), token);
            var second = await builder.BuildAsync<UserPlanReadModel, UserPlanId>(query, new Pagination(1, first.Info.Next, null), token);
            var previous = await builder.BuildAsync<UserPlanReadModel, UserPlanId>(query, new Pagination(1, null, second.Info.Previous), token);

            Assert.Equal("First", Assert.Single(first.Dtos).Name.Value);
            Assert.NotNull(first.Info.Next);
            Assert.Equal("Second", Assert.Single(second.Dtos).Name.Value);
            Assert.NotNull(second.Info.Previous);
            Assert.Null(second.Info.Next);
            Assert.Equal("First", Assert.Single(previous.Dtos).Name.Value);
            Assert.Equal(2, first.Info.TotalItemsCount);

            var firstId = UserPlanId.Create(Guid.Parse("00000000-0000-0000-0000-000000000001"));
            var secondId = UserPlanId.Create(Guid.Parse("00000000-0000-0000-0000-000000000002"));
            db.UserPlans.AddRange(
                UserPlan.Create(secondId, createdAt, UserPlanName.Create("Same"), null, null, true),
                UserPlan.Create(firstId, createdAt, UserPlanName.Create("Same"), 3, 5, false));
            await db.SaveChangesAsync(token);

            var allPlans = await repository.ListAsync(token);
            Assert.Equal(s_allPlanNames, allPlans.Select(plan => plan.Name));
            Assert.True(allPlans[1].IsHidden);
            Assert.Null(allPlans[1].MaxFeedsPerUser);
            Assert.Equal(firstId, allPlans[2].Id);
            Assert.Equal(3, allPlans[2].MaxFeedsPerUser);
            Assert.Equal(5, allPlans[2].MaxSubscriptionsPerFeed);
            Assert.False(allPlans[2].IsHidden);
            Assert.Equal(secondId, allPlans[3].Id);
            Assert.True(allPlans[3].IsHidden);
            Assert.True(await repository.ExistsAsync(UserPlanIds.HiddenUnlimited, token));
            Assert.False(await repository.ExistsAsync(UserPlanId.Create(Guid.NewGuid()), token));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }
}
