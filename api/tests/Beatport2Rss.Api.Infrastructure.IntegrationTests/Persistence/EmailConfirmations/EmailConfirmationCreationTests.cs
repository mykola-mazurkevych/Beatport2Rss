using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;
using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Persistence.Repositories;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.Miscellaneous;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Mediator;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence.EmailConfirmations;

public sealed class EmailConfirmationCreationTests
{
    [Fact]
    public async Task ManualActivation_DoesNotConfirmEmail()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = new DbContextOptionsBuilder<ApiDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var context = new ApiDbContext(options);
        var userId = UserId.Create(Guid.NewGuid());
        var email = EmailAddress.Create("user@example.test");
        var now = DateTimeOffset.UtcNow;
        context.Users.Add(User.Create(
            userId,
            now,
            email,
            PasswordHash.Create("hash"),
            null,
            null,
            UserStatus.Pending,
            null,
            UserPlanIds.Demo));
        context.EmailConfirmations.Add(EmailConfirmation.Create(
            EmailConfirmationId.Create(Guid.NewGuid()), now, userId, email, now.AddHours(24)));
        await context.SaveChangesAsync(cancellationToken);
        var services = new ServiceCollection()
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
            .AddSingleton<IUnitOfWork>(new ContextUnitOfWork(context));
        await using var provider = services.BuildServiceProvider();

        var result = await provider.GetRequiredService<IMediator>()
            .Send(new UpdateUserStatusCommand(userId, IsActive: true, email.Value), cancellationToken);
        context.ChangeTracker.Clear();

        Assert.True(result.IsSuccess);
        Assert.Equal(UserStatus.Active, (await context.Users.SingleAsync(cancellationToken)).Status);
        Assert.Null((await context.EmailConfirmations.SingleAsync(cancellationToken)).ConfirmedAt);
    }

    [Fact]
    public async Task Resend_PersistsNewConfirmationWithoutChangingPreviousLink()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var options = new DbContextOptionsBuilder<ApiDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var now = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
        var userId = UserId.Create(Guid.NewGuid());
        var email = EmailAddress.Create("user@example.test");
        var previousId = EmailConfirmationId.Create(Guid.NewGuid());
        await using var context = new ApiDbContext(options);
        context.Users.Add(User.Create(
            userId,
            now,
            email,
            PasswordHash.Create("hash"),
            null,
            null,
            UserStatus.Pending,
            null,
            UserPlanIds.Demo));
        context.EmailConfirmations.Add(EmailConfirmation.Create(previousId, now.AddHours(-1), userId, email, now.AddHours(23)));
        await context.SaveChangesAsync(cancellationToken);

        var outbox = new CapturingOutbox();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PersistentSessionOptions:IdleTimeoutInDays"] = "30",
            ["PersistentSessionOptions:AbsoluteLifetimeInDays"] = "90",
            ["EmailConfirmationOptions:IsEnabled"] = "true",
            ["EmailConfirmationOptions:LifetimeInHours"] = "24",
            ["EmailConfirmationOptions:From"] = "no-reply@example.test",
            ["EmailConfirmationOptions:Uri"] = "https://example.test/confirm-email",
        }).Build();
        var services = new ServiceCollection()
            .AddApplication(configuration)
            .AddSingleton<IEmailConfirmationCommandRepository>(
                new EmailConfirmationCommandRepository(context.EmailConfirmations))
            .AddSingleton<IUserCommandRepository>(
                new UserCommandRepository(context))
            .AddMiscellaneous()
            .AddSingleton<ISessionCommandRepository>(provider => new SessionCommandRepository(provider.GetRequiredService<IClock>(), context))
            .AddSingleton<IDatabaseTransaction>(new DatabaseTransaction(context))
            .AddSingleton<IIntegrationEventOutbox>(outbox)
            .AddSingleton<IUnitOfWork>(new ContextUnitOfWork(context))
            .AddSingleton<IClock>(new FixedClock(now));
        await using var provider = services.BuildServiceProvider();

        var result = await provider.GetRequiredService<IMediator>()
            .Send(new CreateEmailConfirmationCommand(userId), cancellationToken);
        context.ChangeTracker.Clear();
        var stored = await context.EmailConfirmations.AsNoTracking().ToListAsync(cancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, stored.Count);
        var previous = Assert.Single(stored, confirmation => confirmation.Id == previousId);
        Assert.Equal(now.AddHours(23), previous.ExpiresAt);
        Assert.Null(previous.ConfirmedAt);
        var created = Assert.Single(stored, confirmation => confirmation.Id != previousId);
        Assert.Equal(userId, created.UserId);
        Assert.Equal(email, created.EmailAddress);
        Assert.Equal(now.AddHours(24), created.ExpiresAt);
        Assert.Equal(created.Id.Value, Assert.IsType<EmailConfirmationCreated>(Assert.Single(outbox.Events)).EmailConfirmationId);
    }

    private sealed class CapturingOutbox : IIntegrationEventOutbox
    {
        public List<IIntegrationEvent> Events { get; } = [];

        public Task EnqueueAsync<TEvent>(TEvent integrationEvent, CancellationToken cancellationToken = default)
            where TEvent : IIntegrationEvent
        {
            Events.Add(integrationEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class ContextUnitOfWork(ApiDbContext context) : IUnitOfWork
    {
        public async Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            await context.SaveChangesAsync(cancellationToken);
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;
        public DateOnly UtcToday => DateOnly.FromDateTime(now.UtcDateTime);
    }
}
