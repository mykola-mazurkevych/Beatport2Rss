using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.IntegrationEvents;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Api.Infrastructure.Persistence.Seeders;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.Miscellaneous;
using Beatport2Rss.Common.Miscellaneous.Interfaces;
using Beatport2Rss.Common.Testing;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Npgsql;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence.EmailConfirmations;

[Collection("PostgreSQL")]
public sealed class EmailConfirmedActivationTests(PostgresFixture postgres)
{
    [Theory]
    [InlineData(UserStatus.Pending, "User@example.test", UserStatus.Active)]
    [InlineData(UserStatus.Pending, "user@example.test", UserStatus.Active)]
    [InlineData(UserStatus.Pending, "other@example.test", UserStatus.Pending)]
    [InlineData(UserStatus.Active, "User@example.test", UserStatus.Active)]
    public async Task Cascade_HandlesMatchingEmailIgnoringCase_AndReplayIsNoOp(
        UserStatus initialStatus,
        string currentEmail,
        UserStatus expectedStatus)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = CreateOptions(postgres.ConnectionString);
        await using var context = new ApiDbContext(options);
        await context.Database.EnsureCreatedAsync(cancellationToken);

        try
        {
            var userId = await SeedUserAsync(context, initialStatus, currentEmail, cancellationToken);
            var message = new EmailConfirmed(Guid.NewGuid(), DateTimeOffset.UtcNow, userId.Value, "User@example.test");
            await using var provider = CreateProvider(context);
            var mediator = provider.GetRequiredService<IMediator>();

            await EmailConfirmedHandler.Handle(message, mediator, cancellationToken);
            context.ChangeTracker.Clear();
            var first = await context.Users.SingleAsync(cancellationToken);
            Assert.Equal(expectedStatus, first.Status);
            var version = context.Entry(first).Property<uint>("xmin").CurrentValue;
            context.ChangeTracker.Clear();

            await EmailConfirmedHandler.Handle(message, mediator, cancellationToken);
            context.ChangeTracker.Clear();
            var replayed = await context.Users.SingleAsync(cancellationToken);
            Assert.Equal(expectedStatus, replayed.Status);
            Assert.Equal(version, context.Entry(replayed).Property<uint>("xmin").CurrentValue);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Theory]
    [InlineData("other@example.test", UserStatus.Pending)]
    [InlineData("user@example.test", UserStatus.Active)]
    public async Task Activation_RejectsStaleWrite_AndRetryRespectsEmailChanges(
        string newEmailAddress,
        UserStatus expectedStatus)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = CreateOptions(postgres.ConnectionString);
        await using var writer = new ApiDbContext(options);
        await writer.Database.EnsureCreatedAsync(cancellationToken);

        try
        {
            var userId = await SeedUserAsync(writer, UserStatus.Pending, "User@example.test", cancellationToken);
            await using var consumer = new ApiDbContext(options);
            await using var provider = CreateProvider(consumer);
            var mediator = provider.GetRequiredService<IMediator>();
            var message = new EmailConfirmed(Guid.NewGuid(), DateTimeOffset.UtcNow, userId.Value, "User@example.test");
            await consumer.Users.SingleAsync(cancellationToken);

            // Commit a concurrent edit after the consumer has read the pending user.
            var edited = await writer.Users.SingleAsync(cancellationToken);
            edited.UpdateEmailAddress(EmailAddress.Create(newEmailAddress));
            writer.Entry(edited).Property(user => user.EmailAddress).IsModified = true;
            await writer.SaveChangesAsync(cancellationToken);

            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() =>
                EmailConfirmedHandler.Handle(message, mediator, cancellationToken));

            consumer.ChangeTracker.Clear();
            await EmailConfirmedHandler.Handle(message, mediator, cancellationToken);
            writer.ChangeTracker.Clear();
            var stored = await writer.Users.SingleAsync(cancellationToken);
            Assert.Equal(expectedStatus, stored.Status);
            Assert.Equal(newEmailAddress, stored.EmailAddress.Value);
        }
        finally
        {
            await writer.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    [Fact]
    public void UserMapping_UsesPostgresSystemVersionForAtomicConcurrencyCheck()
    {
        var options = new DbContextOptionsBuilder<ApiDbContext>()
            .UseNpgsql("Host=localhost;Database=unused;Username=unused;Password=unused").Options;
        using var context = new ApiDbContext(options);
        var version = context.Model.FindEntityType(typeof(User))!.FindProperty("xmin");

        Assert.NotNull(version);
        Assert.True(version.IsConcurrencyToken);
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.OnAddOrUpdate, version.ValueGenerated);
        Assert.DoesNotContain("\"xmin\"", context.Database.GenerateCreateScript(), StringComparison.Ordinal);
    }

    private static DbContextOptions<ApiDbContext> CreateOptions(string connectionString)
    {
        var connection = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Database = $"email_activation_test_{Guid.NewGuid():N}",
            Pooling = false,
        };
        return new DbContextOptionsBuilder<ApiDbContext>().UseNpgsql(connection.ConnectionString).Options;
    }

    private static async Task<UserId> SeedUserAsync(
        ApiDbContext context,
        UserStatus status,
        string emailAddress,
        CancellationToken cancellationToken)
    {
        await UserPlansSeeder.SeedAsync(context.UserPlans, cancellationToken);
        var id = UserId.Create(Guid.NewGuid());
        context.Users.Add(User.Create(
            id,
            DateTimeOffset.UtcNow,
            EmailAddress.Create(emailAddress),
            PasswordHash.Create("hash"),
            null,
            null,
            status,
            null,
            UserPlanIds.Demo));
        await context.SaveChangesAsync(cancellationToken);
        context.ChangeTracker.Clear();
        return id;
    }

    private static ServiceProvider CreateProvider(ApiDbContext context) =>
        new ServiceCollection()
            .AddApplication(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PersistentSessionOptions:IdleTimeoutInDays"] = "30",
                ["PersistentSessionOptions:AbsoluteLifetimeInDays"] = "90",
                ["EmailConfirmationOptions:IsEnabled"] = "false",
                ["EmailConfirmationOptions:LifetimeInHours"] = "24",
                ["EmailConfirmationOptions:From"] = "no-reply@example.test",
                ["EmailConfirmationOptions:Uri"] = "https://example.test/confirm-email",
            }).Build())
            .AddSingleton<IUserCommandRepository>(new UserCommandRepository(context))
            .AddMiscellaneous()
            .AddSingleton<ISessionCommandRepository>(provider => new SessionCommandRepository(provider.GetRequiredService<IClock>(), context))
            .AddSingleton<IDatabaseTransaction>(new DatabaseTransaction(context))
            .AddSingleton<IUnitOfWork>(new ContextUnitOfWork(context))
            .BuildServiceProvider();

    private sealed class ContextUnitOfWork(ApiDbContext context) : IUnitOfWork
    {
        public async Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            await context.SaveChangesAsync(cancellationToken);
    }
}
