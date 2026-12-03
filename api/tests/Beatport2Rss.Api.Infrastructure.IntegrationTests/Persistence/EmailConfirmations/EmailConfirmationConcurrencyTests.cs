using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Api.Infrastructure.Persistence.Seeders;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence.EmailConfirmations;

public sealed class EmailConfirmationConcurrencyTests
{
    private const string ConnectionVariable = "EMAIL_CONFIRMATION_TEST_POSTGRES";
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
    public static bool HasPostgres => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(ConnectionVariable));

    [Fact(Skip = "Set EMAIL_CONFIRMATION_TEST_POSTGRES to a test PostgreSQL server with database creation rights.", SkipUnless = nameof(HasPostgres))]
    public async Task ConcurrentConfirmations_CommitOneEvent_AndRejectStaleWrite()
    {
        var token = TestContext.Current.CancellationToken;
        var options = CreateOptions();
        await using var setup = new ApiDbContext(options);
        await setup.Database.EnsureCreatedAsync(token);
        try
        {
            var id = await SeedAsync(setup, token);
            var barrier = new ReadBarrier(2);
            var firstTask = ConfirmAsync(options, id, barrier, token);
            var secondTask = ConfirmAsync(options, id, barrier, token);
            var outcomes = await Task.WhenAll(firstTask, secondTask);

            Assert.Single(outcomes, outcome => outcome);
            Assert.Single(outcomes, outcome => !outcome);
            setup.ChangeTracker.Clear();
            var confirmation = await setup.EmailConfirmations.SingleAsync(token);
            Assert.Equal(Now, confirmation.ConfirmedAt);
            Assert.Equal(1, await EventCountAsync(setup, token));

            await using var retry = new ApiDbContext(options);
            await using var retryServices = CreateProvider(retry);
            var result = await retryServices.GetRequiredService<IMediator>().Send(new ConfirmEmailConfirmationCommand(id, true), token);
            Assert.True(result.IsFailed);
            Assert.Equal(1, await EventCountAsync(setup, token));
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact(Skip = "Set EMAIL_CONFIRMATION_TEST_POSTGRES to a test PostgreSQL server with database creation rights.", SkipUnless = nameof(HasPostgres))]
    public async Task EmailChangedBeforeConfirmation_RejectsLinkWithoutEvent()
    {
        var token = TestContext.Current.CancellationToken;
        var options = CreateOptions();
        await using var setup = new ApiDbContext(options);
        await setup.Database.EnsureCreatedAsync(token);
        try
        {
            var id = await SeedAsync(setup, token);
            var user = await setup.Users.SingleAsync(token);
            user.UpdateEmailAddress(EmailAddress.Create("other@example.test"));
            await setup.SaveChangesAsync(token);

            await using var context = new ApiDbContext(options);
            await using var services = CreateProvider(context);
            var result = await services.GetRequiredService<IMediator>().Send(new ConfirmEmailConfirmationCommand(id, true), token);
            Assert.True(result.IsFailed);
            setup.ChangeTracker.Clear();
            Assert.Null((await setup.EmailConfirmations.SingleAsync(token)).ConfirmedAt);
            Assert.Equal(0, await EventCountAsync(setup, token));
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact(Skip = "Set EMAIL_CONFIRMATION_TEST_POSTGRES to a test PostgreSQL server with database creation rights.", SkipUnless = nameof(HasPostgres))]
    public async Task UserRepository_RequiresMatchingIdAndExactEmail()
    {
        var token = TestContext.Current.CancellationToken;
        var options = CreateOptions();
        await using var setup = new ApiDbContext(options);
        await setup.Database.EnsureCreatedAsync(token);
        try
        {
            await SeedAsync(setup, token);
            var user = await setup.Users.SingleAsync(token);
            var repository = new UserCommandRepository(setup.Users);
            Assert.True(await repository.ExistsAsync(user.Id, user.EmailAddress, token));
            Assert.False(await repository.ExistsAsync(UserId.Create(Guid.NewGuid()), user.EmailAddress, token));
            Assert.False(await repository.ExistsAsync(user.Id, EmailAddress.Create("other@example.test"), token));
            Assert.False(await repository.ExistsAsync(user.Id, EmailAddress.Create("USER@example.test"), token));
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Theory(Skip = "Set EMAIL_CONFIRMATION_TEST_POSTGRES to a test PostgreSQL server with database creation rights.", SkipUnless = nameof(HasPostgres))]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EnqueueOrSaveFailure_RollsBackConfirmationAndEvent(bool failEnqueue)
    {
        var token = TestContext.Current.CancellationToken;
        var options = CreateOptions();
        await using var setup = new ApiDbContext(options);
        await setup.Database.EnsureCreatedAsync(token);
        try
        {
            var id = await SeedAsync(setup, token);
            await using (var context = new ApiDbContext(options))
            await using (var services = CreateProvider(context, failEnqueue: failEnqueue, failSave: !failEnqueue))
            {
                await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                    await services.GetRequiredService<IMediator>().Send(new ConfirmEmailConfirmationCommand(id, true), token));
            }
            setup.ChangeTracker.Clear();
            Assert.Null((await setup.EmailConfirmations.SingleAsync(token)).ConfirmedAt);
            Assert.Equal(0, await EventCountAsync(setup, token));
        }
        finally
        {
            await setup.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void ConfirmationMapping_UsesPostgresSystemVersion()
    {
        var options = new DbContextOptionsBuilder<ApiDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused").Options;
        using var context = new ApiDbContext(options);
        var version = context.Model.FindEntityType(typeof(EmailConfirmation))!.FindProperty("xmin");

        Assert.NotNull(version);
        Assert.True(version.IsConcurrencyToken);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAddOrUpdate, version.ValueGenerated);
        Assert.DoesNotContain("\"xmin\"", context.Database.GenerateCreateScript(), StringComparison.Ordinal);
    }

    private static async Task<bool> ConfirmAsync(
        DbContextOptions<ApiDbContext> options, EmailConfirmationId id, ReadBarrier barrier, CancellationToken token)
    {
        await using var context = new ApiDbContext(options);
        await using var provider = CreateProvider(context, barrier);
        try
        {
            var result = await provider.GetRequiredService<IMediator>().Send(new ConfirmEmailConfirmationCommand(id, true), token);
            Assert.True(result.IsSuccess);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    private static DbContextOptions<ApiDbContext> CreateOptions()
    {
        var connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable(ConnectionVariable))
        {
            Database = $"email_confirmation_test_{Guid.NewGuid():N}",
            Pooling = false,
        };
        return new DbContextOptionsBuilder<ApiDbContext>().UseNpgsql(connection.ConnectionString).Options;
    }

    private static async Task<EmailConfirmationId> SeedAsync(ApiDbContext context, CancellationToken token)
    {
        await UserPlansSeeder.SeedAsync(context.UserPlans, token);
        var userId = UserId.Create(Guid.NewGuid());
        var email = EmailAddress.Create("user@example.test");
        var id = EmailConfirmationId.Create(Guid.NewGuid());
        context.Users.Add(User.Create(userId, Now, email, PasswordHash.Create("hash"),
            null, null, UserStatus.Pending, null, UserPlanIds.Demo));
        context.EmailConfirmations.Add(EmailConfirmation.Create(id, Now, userId, email, Now.AddHours(24)));
        await context.SaveChangesAsync(token);
        await context.Database.ExecuteSqlRawAsync("CREATE TABLE api.test_confirmation_events (id uuid PRIMARY KEY)", token);
        context.ChangeTracker.Clear();
        return id;
    }

    private static async Task<int> EventCountAsync(ApiDbContext context, CancellationToken token) =>
        await context.Database.SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM api.test_confirmation_events").SingleAsync(token);

    private static ServiceProvider CreateProvider(
        ApiDbContext context, ReadBarrier? barrier = null, bool failEnqueue = false, bool failSave = false)
    {
        var repository = new EmailConfirmationCommandRepository(context.EmailConfirmations);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["EmailConfirmationOptions:IsEnabled"] = "true",
            ["EmailConfirmationOptions:LifetimeInHours"] = "24",
            ["EmailConfirmationOptions:From"] = "no-reply@example.test",
            ["EmailConfirmationOptions:Uri"] = "https://example.test/confirm-email",
        }).Build();
        return new ServiceCollection()
            .AddApplication(configuration)
            .AddSingleton<IEmailConfirmationCommandRepository>(barrier is null ? repository : new BarrierRepository(repository, barrier))
            .AddSingleton<IUserCommandRepository>(new UserCommandRepository(context.Users))
            .AddSingleton<IIntegrationEventOutbox>(new TransactionalTestOutbox(context, failEnqueue))
            .AddSingleton<IUnitOfWork>(new TransactionalTestUnitOfWork(context, failSave))
            .AddSingleton<IClock>(new FixedClock())
            .BuildServiceProvider();
    }

    private sealed class BarrierRepository(IEmailConfirmationCommandRepository inner, ReadBarrier barrier) : IEmailConfirmationCommandRepository
    {
        public Task AddAsync(EmailConfirmation confirmation, CancellationToken cancellationToken = default) =>
            inner.AddAsync(confirmation, cancellationToken);

        public void Update(EmailConfirmation confirmation) => inner.Update(confirmation);

        public async Task<EmailConfirmation?> FindAsync(EmailConfirmationId id, CancellationToken cancellationToken = default)
        {
            var confirmation = await inner.FindAsync(id, cancellationToken);
            await barrier.WaitAsync(cancellationToken);
            return confirmation;
        }
    }

    private sealed class ReadBarrier(int participants)
    {
        private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _remaining = participants;

        public async Task WaitAsync(CancellationToken cancellationToken)
        {
            if (Interlocked.Decrement(ref _remaining) == 0)
            {
                _ready.TrySetResult();
            }

            await _ready.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
    }

    private sealed class TransactionalTestOutbox(ApiDbContext context, bool fail) : IIntegrationEventOutbox
    {
        public async Task EnqueueAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
            where TEvent : IIntegrationEvent
        {
            var message = Assert.IsType<EmailConfirmed>(integrationEvent);
            await context.Database.BeginTransactionAsync(cancellationToken);
            await context.Database.ExecuteSqlAsync(
                $"INSERT INTO api.test_confirmation_events (id) VALUES ({message.Id})", cancellationToken);
            if (fail)
            {
                throw new InvalidOperationException("enqueue failed");
            }
        }
    }

    private sealed class TransactionalTestUnitOfWork(ApiDbContext context, bool fail) : IUnitOfWork
    {
        public async Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            await context.SaveChangesAsync(cancellationToken);
            if (fail)
            {
                throw new InvalidOperationException("save failed");
            }
            await context.Database.CommitTransactionAsync(cancellationToken);
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => Now;
        public DateOnly UtcToday => DateOnly.FromDateTime(Now.UtcDateTime);
    }
}
