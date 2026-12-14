using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Migrations;
using Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Common.Domain.Common;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence.EmailConfirmations;

public sealed class EmailConfirmationQueryTests
{
    [Fact]
    public async Task FindAsync_ShouldReturnOnlyRequestedConfirmation()
    {
        var options = new DbContextOptionsBuilder<ApiDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var context = new ApiDbContext(options);
        var id = EmailConfirmationId.Create(Guid.NewGuid());
        var expiresAt = new DateTimeOffset(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);
        var confirmedAt = expiresAt.AddHours(-1);
        var emailAddress = EmailAddress.Create("jane@example.test");
        context.EmailConfirmationQueryModels.AddRange(
            new EmailConfirmationQueryModel(id, "Jane", "Doe", emailAddress, expiresAt, confirmedAt),
            new EmailConfirmationQueryModel(
                EmailConfirmationId.Create(Guid.NewGuid()),
                null,
                null,
                EmailAddress.Create("other@example.test"),
                expiresAt.AddDays(1),
                null));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var repository = new EmailConfirmationQueryRepository(context.EmailConfirmationQueryModels.AsNoTracking());

        var result = await repository.FindAsync(id, TestContext.Current.CancellationToken);
        var missing = await repository.FindAsync(
            EmailConfirmationId.Create(Guid.NewGuid()),
            TestContext.Current.CancellationToken);

        Assert.NotNull(result);
        Assert.Equal(id, result.Id);
        Assert.Equal("Jane", result.FirstName);
        Assert.Equal("Doe", result.LastName);
        Assert.Equal(emailAddress, result.EmailAddress);
        Assert.Equal(expiresAt, result.ExpiresAt);
        Assert.Equal(confirmedAt, result.ConfirmedAt);
        Assert.Null(missing);
    }

    [Fact]
    public void Query_ShouldTranslateIdentifierFilterAgainstView()
    {
        var options = new DbContextOptionsBuilder<ApiDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused")
            .Options;
        using var context = new ApiDbContext(options);
        var id = EmailConfirmationId.Create(Guid.NewGuid());

        var sql = context.EmailConfirmationQueryModels
            .Where(confirmation => confirmation.Id == id)
            .Select(confirmation => new { confirmation.Id, confirmation.ExpiresAt, confirmation.ConfirmedAt })
            .ToQueryString();

        Assert.Contains("FROM api.\"vwEmailConfirmations\"", sql, StringComparison.Ordinal);
        Assert.Contains("WHERE", sql, StringComparison.Ordinal);
        Assert.Contains("\"Id\" =", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Migration_ShouldUseEmbeddedViewScripts()
    {
        var originalMigration = new AddedEmailConfirmationsView();
        var originalUp = Assert.IsType<SqlOperation>(Assert.Single(originalMigration.UpOperations)).Sql;
        var originalDown = Assert.IsType<SqlOperation>(Assert.Single(originalMigration.DownOperations)).Sql;
        var migration = new ExtendedEmailConfirmationsView();
        var up = Assert.IsType<SqlOperation>(Assert.Single(migration.UpOperations)).Sql;
        var down = Assert.IsType<SqlOperation>(Assert.Single(migration.DownOperations)).Sql;

        Assert.Equal("DROP VIEW IF EXISTS \"api\".\"vwEmailConfirmations\";", originalDown.Trim());
        Assert.Contains("CREATE VIEW \"api\".\"vwEmailConfirmations\"", originalUp, StringComparison.Ordinal);
        Assert.Contains("C.\"Id\"", originalUp, StringComparison.Ordinal);
        Assert.Contains("C.\"ExpiresAt\"", originalUp, StringComparison.Ordinal);
        Assert.Contains("C.\"ConfirmedAt\"", originalUp, StringComparison.Ordinal);
        Assert.DoesNotContain("JOIN", originalUp, StringComparison.Ordinal);
        Assert.Equal(originalUp, down);
        Assert.Contains("CREATE VIEW \"api\".\"vwEmailConfirmations\"", up, StringComparison.Ordinal);
        Assert.Contains("EC.\"Id\"", up, StringComparison.Ordinal);
        Assert.Contains("U.\"FirstName\"", up, StringComparison.Ordinal);
        Assert.Contains("U.\"LastName\"", up, StringComparison.Ordinal);
        Assert.Contains("EC.\"EmailAddress\"", up, StringComparison.Ordinal);
        Assert.Contains("EC.\"ExpiresAt\"", up, StringComparison.Ordinal);
        Assert.Contains("EC.\"ConfirmedAt\"", up, StringComparison.Ordinal);
        Assert.Contains("FROM \"api\".\"EmailConfirmations\" AS EC", up, StringComparison.Ordinal);
        Assert.Contains("INNER JOIN \"api\".\"Users\" AS U", up, StringComparison.Ordinal);
    }

    [Fact]
    public void RestoredViewsMigration_ShouldLoadVersionedScripts()
    {
        var migration = new RestoredViews();
        string[] names = ["vwUsers", "vwTags", "vwFeeds", "vwSessions", "vwSubscriptions", "vwSubscriptionTags"];

        Assert.Equal(names.Length, migration.UpOperations.Count);
        Assert.Equal(names.Length, migration.DownOperations.Count);
        foreach (var name in names)
        {
            Assert.Contains(migration.UpOperations, operation =>
                operation is SqlOperation sql &&
                sql.Sql.Contains($"CREATE VIEW \"api\".\"{name}\"", StringComparison.Ordinal));
            Assert.Contains(migration.DownOperations, operation =>
                operation is SqlOperation sql &&
                sql.Sql.Contains($"DROP VIEW IF EXISTS \"api\".\"{name}\"", StringComparison.Ordinal));
        }
    }
}
