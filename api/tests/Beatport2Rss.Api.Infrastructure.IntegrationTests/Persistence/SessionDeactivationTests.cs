using Beatport2Rss.Api.Application.UseCases.Sessions.Commands;
using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Api.Infrastructure.Persistence.Seeders;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.Miscellaneous.Interfaces;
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
    public async Task PersistentActivity_UpdatesTheSessionView_WithoutRevivingExpiredSessions(bool revokeDuringSave)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = CreateOptions();
        await using var context = new ApiDbContext(options);
        try
        {
            await context.Database.MigrateAsync(cancellationToken);
            await UserPlansSeeder.SeedAsync(context.UserPlans, cancellationToken);
            var start = DateTimeOffset.UtcNow;
            var user = User.Create(
                UserId.Create(Guid.NewGuid()),
                start,
                EmailAddress.Create("activity@example.test"),
                PasswordHash.Create("hash"),
                null,
                null,
                UserStatus.Active,
                null,
                UserPlanIds.Demo);
            var session = Session.Create(
                SessionId.Create(Guid.NewGuid()),
                start,
                user.Id,
                RefreshTokenHash.Create(new byte[32]),
                start.AddDays(30),
                null,
                null,
                absoluteExpiration: start.AddDays(5),
                idleTimeoutInDays: 3);
            context.Users.Add(user);
            var idleSession = Session.Create(
                SessionId.Create(Guid.NewGuid()),
                start,
                user.Id,
                RefreshTokenHash.Create(new byte[32]),
                start.AddDays(30),
                null,
                null,
                absoluteExpiration: start.AddDays(5),
                idleTimeoutInDays: 3);
            context.Sessions.AddRange(session, idleSession);
            await context.SaveChangesAsync(cancellationToken);
            context.ChangeTracker.Clear();

            var clock = new TestClock { UtcNow = start.AddDays(2) };
            var rotatedHash = RefreshTokenHash.Create(Enumerable.Repeat((byte)1, 32).ToArray());
            var unitOfWork = new TestUnitOfWork(context)
            {
                BeforeSave = async () =>
                {
                    await using var concurrentContext = new ApiDbContext(options);
                    var concurrentSession = await concurrentContext.Sessions.SingleAsync(value => value.Id == session.Id, cancellationToken);
                    if (revokeDuringSave)
                    {
                        concurrentContext.Sessions.Remove(concurrentSession);
                    }
                    else
                    {
                        concurrentSession.Refresh(rotatedHash, start.AddDays(30));
                    }

                    await concurrentContext.SaveChangesAsync(cancellationToken);
                },
            };
            var commands = new RecordSessionActivityCommandHandler(new SessionCommandRepository(clock, context), unitOfWork, clock);
            var queries = new SessionQueryRepository(clock, context.SessionQueryModels.AsNoTracking());
            Assert.True(await queries.ExistsAsync(user.Id, session.Id, cancellationToken));
            var result = await commands.Handle(new RecordSessionActivityCommand(session.Id), cancellationToken);
            Assert.Equal(!revokeDuringSave, result.IsSuccess);
            if (revokeDuringSave)
            {
                Assert.False(await queries.ExistsAsync(user.Id, session.Id, cancellationToken));
                return;
            }

            var persisted = await context.Sessions.AsNoTracking().SingleAsync(value => value.Id == session.Id, cancellationToken);
            Assert.Equal(rotatedHash, persisted.RefreshTokenHash);
            clock.UtcNow = start.AddDays(4);
            Assert.False(await queries.ExistsAsync(user.Id, idleSession.Id, cancellationToken));
            Assert.False((await commands.Handle(new RecordSessionActivityCommand(idleSession.Id), cancellationToken)).IsSuccess);
            Assert.True((await commands.Handle(new RecordSessionActivityCommand(session.Id), cancellationToken)).IsSuccess);
            Assert.True(await queries.ExistsAsync(user.Id, session.Id, cancellationToken));
            clock.UtcNow = start.AddDays(5);
            Assert.False(await queries.ExistsAsync(user.Id, session.Id, cancellationToken));
            Assert.False((await commands.Handle(new RecordSessionActivityCommand(session.Id), cancellationToken)).IsSuccess);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Deactivation_RevokesPersistentSessionsEvenAfterReactivation(bool concurrentSignIn)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = CreateOptions();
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
                absoluteExpiration: now.AddDays(90),
                idleTimeoutInDays: 30);
            var regularSession = Session.Create(SessionId.Create(Guid.NewGuid()), now, user.Id, RefreshTokenHash.Create(new byte[32]), now.AddDays(30), null, null);
            context.Users.Add(user);
            context.Sessions.AddRange(session, regularSession);
            await context.SaveChangesAsync(cancellationToken);

            context.ChangeTracker.Clear();
            var clock = new TestClock { UtcNow = now };
            var handler = new UpdateUserStatusCommandHandler(new UserCommandRepository(context), new TestUnitOfWork(context), new SessionCommandRepository(clock, context), new DatabaseTransaction(context));
            var command = new UpdateUserStatusCommand(user.Id, false, user.EmailAddress.Value);
            if (concurrentSignIn)
            {
                await DeactivateDuringSignInAsync(options, context, handler, command, cancellationToken);
            }
            else
            {
                Assert.True((await handler.Handle(command, cancellationToken)).IsSuccess);
            }

            Assert.Equal(UserStatus.Inactive, await context.Users.Select(value => value.Status).SingleAsync(cancellationToken));
            Assert.Equal(regularSession.Id, (await context.Sessions.SingleAsync(cancellationToken)).Id);

            Assert.True((await handler.Handle(command with { IsActive = true }, cancellationToken)).IsSuccess);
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
        UpdateUserStatusCommandHandler handler,
        UpdateUserStatusCommand command,
        CancellationToken cancellationToken)
    {
        await using var loginContext = new ApiDbContext(options);
        await using var loginTransaction = await loginContext.Database.BeginTransactionAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;
        loginContext.Sessions.Add(Session.Create(
            SessionId.Create(Guid.NewGuid()),
            now,
            command.UserId,
            RefreshTokenHash.Create(new byte[32]),
            now.AddDays(30),
            null,
            null,
            absoluteExpiration: now.AddDays(90),
            idleTimeoutInDays: 30));
        await loginContext.SaveChangesAsync(cancellationToken);

        await deactivationContext.Database.OpenConnectionAsync(cancellationToken);
        var deactivationPid = ((NpgsqlConnection)deactivationContext.Database.GetDbConnection()).ProcessID;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        var deactivation = handler.Handle(command, timeout.Token).AsTask();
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
            Assert.True((await deactivation).IsSuccess);
            await deactivationContext.Database.CloseConnectionAsync();
        }
    }

    private DbContextOptions<ApiDbContext> CreateOptions()
    {
        var connection = new NpgsqlConnectionStringBuilder(postgres.ConnectionString)
        {
            Database = $"session_test_{Guid.NewGuid():N}",
            Pooling = false,
        };
        return new DbContextOptionsBuilder<ApiDbContext>().UseNpgsql(connection.ConnectionString).Options;
    }

    private sealed class TestUnitOfWork(ApiDbContext context) : IUnitOfWork
    {
        private bool _invoked;

        public Func<Task>? BeforeSave { get; init; }

        public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            if (BeforeSave is not null && !_invoked)
            {
                _invoked = true;
                await BeforeSave();
            }

            await context.SaveChangesAsync(cancellationToken);
        }
    }

    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; }

        public DateOnly UtcToday => DateOnly.FromDateTime(UtcNow.UtcDateTime);
    }
}
