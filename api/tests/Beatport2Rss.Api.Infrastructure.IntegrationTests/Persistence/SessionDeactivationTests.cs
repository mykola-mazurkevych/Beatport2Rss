using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Api.Infrastructure.Persistence.Seeders;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.Testing;

using Microsoft.EntityFrameworkCore;

using Npgsql;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence;

[Collection("PostgreSQL")]
public sealed class SessionDeactivationTests(PostgresFixture postgres)
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Deactivation_RevokesPersistentSessionsEvenAfterReactivation(bool concurrentSignIn)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connection = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Database = $"session_deactivation_test_{Guid.NewGuid():N}",
            Pooling = false,
        };
        var options = new DbContextOptionsBuilder<ApiDbContext>().UseNpgsql(connection.ConnectionString).Options;
        await using var context = new ApiDbContext(options);
        try
        {
            await context.Database.MigrateAsync(cancellationToken);
            await UserPlansSeeder.SeedAsync(context.UserPlans, cancellationToken);
            var now = DateTimeOffset.UtcNow;
            var user = User.Create(
                UserId.Create(Guid.NewGuid()),
                now,
                EmailAddress.Create("listener@example.test"),
                PasswordHash.Create("hash"),
                null,
                null,
                UserStatus.Active,
                null,
                UserPlanIds.Demo);
            var session = Session.Create(
                SessionId.Create(Guid.NewGuid()),
                now,
                user.Id,
                RefreshTokenHash.Create(new byte[32]),
                now.AddDays(30),
                null,
                null,
                absoluteExpiration: now.AddDays(90));
            var regularSession = Session.Create(SessionId.Create(Guid.NewGuid()), now, user.Id, RefreshTokenHash.Create(new byte[32]), now.AddDays(30), null, null);
            context.Users.Add(user);
            context.Sessions.AddRange(session, regularSession);
            await context.SaveChangesAsync(cancellationToken);

            user.UpdateStatus(false);
            var repository = new UserCommandRepository(context);
            if (concurrentSignIn)
            {
                await DeactivateDuringSignInAsync(options, context, repository, user.Id, cancellationToken);
            }
            else
            {
                await repository.SaveDeactivationAsync(user.Id, cancellationToken);
            }

            Assert.Equal(UserStatus.Inactive, await context.Users.Select(value => value.Status).SingleAsync(cancellationToken));
            Assert.Equal(regularSession.Id, (await context.Sessions.SingleAsync(cancellationToken)).Id);

            user.UpdateStatus(true);
            await context.SaveChangesAsync(cancellationToken);
            Assert.Equal(regularSession.Id, (await context.Sessions.SingleAsync(cancellationToken)).Id);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private static async Task DeactivateDuringSignInAsync(
        DbContextOptions<ApiDbContext> options,
        ApiDbContext deactivationContext,
        UserCommandRepository repository,
        UserId userId,
        CancellationToken cancellationToken)
    {
        await using var loginContext = new ApiDbContext(options);
        await using var loginTransaction = await loginContext.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        loginContext.Sessions.Add(Session.Create(
            SessionId.Create(Guid.NewGuid()),
            now,
            userId,
            RefreshTokenHash.Create(new byte[32]),
            now.AddDays(30),
            null,
            null,
            absoluteExpiration: now.AddDays(90)));
        await loginContext.SaveChangesAsync(cancellationToken);

        await deactivationContext.Database.OpenConnectionAsync(cancellationToken);
        var deactivationPid = ((NpgsqlConnection)deactivationContext.Database.GetDbConnection()).ProcessID;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var deactivation = repository.SaveDeactivationAsync(userId, timeout.Token);
        try
        {
            while (!deactivation.IsCompleted && !await loginContext.Database.SqlQuery<bool>(
                $"""SELECT cardinality(pg_blocking_pids({deactivationPid})) > 0 AS "Value" """)
                .SingleAsync(timeout.Token))
            {
                await Task.Delay(20, timeout.Token);
            }

            Assert.False(deactivation.IsCompleted);
            await loginTransaction.CommitAsync(timeout.Token);
        }
        finally
        {
            await loginTransaction.DisposeAsync();
            await deactivation;
            await deactivationContext.Database.CloseConnectionAsync();
        }
    }
}
