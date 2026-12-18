using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Options;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;
using Beatport2Rss.Api.Application.UseCases.Users.IntegrationEvents;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.IntegrationEvents.Users;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using FluentResults;

using Mediator;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.EmailConfirmations;

public sealed class CreateEmailConfirmationCommandTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly UserId UserId = UserId.Create(Guid.NewGuid());

    [Theory]
    [InlineData(UserStatus.Pending)]
    [InlineData(UserStatus.Active)]
    [InlineData(UserStatus.Inactive)]
    public async Task Resend_CreatesFreshConfirmationsAndEvents(UserStatus status)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var user = User.Create(
            UserId,
            Now,
            EmailAddress.Create("user@example.test"),
            PasswordHash.Create("hash"),
            null,
            null,
            status,
            null,
            UserPlanIds.Demo);
        var confirmations = new List<EmailConfirmation>();
        var events = new List<EmailConfirmationCreated>();
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        users.Setup(value => value.FindAsync(UserId, cancellationToken)).ReturnsAsync(user);
        var repository = new Mock<IEmailConfirmationCommandRepository>(MockBehavior.Strict);
        repository.Setup(value => value.AddAsync(It.IsAny<EmailConfirmation>(), cancellationToken))
            .Callback<EmailConfirmation, CancellationToken>((confirmation, _) => confirmations.Add(confirmation))
            .Returns(Task.CompletedTask);
        var outbox = new Mock<IIntegrationEventOutbox>(MockBehavior.Strict);
        outbox.Setup(value => value.EnqueueAsync(It.IsAny<EmailConfirmationCreated>(), cancellationToken))
            .Callback<EmailConfirmationCreated, CancellationToken>((message, _) => events.Add(message))
            .Returns(Task.CompletedTask);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        unitOfWork.Setup(value => value.SaveChangesAsync(cancellationToken)).Returns(Task.CompletedTask);
        var clock = new Mock<IClock>(MockBehavior.Strict);
        clock.SetupGet(value => value.UtcNow).Returns(Now);
        var handler = new CreateEmailConfirmationCommandHandler(
            repository.Object, users.Object, outbox.Object, unitOfWork.Object, clock.Object, Options(enabled: true));

        Assert.True((await handler.Handle(new CreateEmailConfirmationCommand(UserId), cancellationToken)).IsSuccess);
        Assert.True((await handler.Handle(new CreateEmailConfirmationCommand(UserId), cancellationToken)).IsSuccess);

        Assert.Equal(2, confirmations.Count);
        Assert.NotEqual(confirmations[0].Id, confirmations[1].Id);
        Assert.Equal(2, events.Count);
        for (var index = 0; index < confirmations.Count; index++)
        {
            Assert.Equal(UserId, confirmations[index].UserId);
            Assert.Equal(user.EmailAddress, confirmations[index].EmailAddress);
            Assert.Equal(Now, confirmations[index].CreatedAt);
            Assert.Equal(Now.AddHours(24), confirmations[index].ExpiresAt);
            Assert.Null(confirmations[index].ConfirmedAt);
            Assert.Equal(confirmations[index].Id.Value, events[index].EmailConfirmationId);
        }

        unitOfWork.Verify(value => value.SaveChangesAsync(cancellationToken), Times.Exactly(2));
    }

    [Fact]
    public async Task Resend_WhenDisabled_ReturnsErrorWithoutWriting()
    {
        var handler = CreateHandler(enabled: false);

        var result = await handler.Handle(new CreateEmailConfirmationCommand(UserId), TestContext.Current.CancellationToken);

        Assert.IsType<UnprocessableError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task Resend_WhenUserIsMissing_ReturnsNotFoundWithoutWriting()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        users.Setup(value => value.FindAsync(UserId, cancellationToken)).ReturnsAsync((User?)null);
        var handler = CreateHandler(enabled: true, users.Object);

        var result = await handler.Handle(new CreateEmailConfirmationCommand(UserId), cancellationToken);

        Assert.IsType<NotFoundError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task UserCreated_WhenUserIsMissing_ThrowsInsteadOfDroppingMessage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(new CreateEmailConfirmationCommand(UserId), cancellationToken))
            .ReturnsAsync(Result.NotFound("User not found."));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => UserCreatedHandler.Handle(
                new UserCreated(Guid.NewGuid(), Now, UserId.Value), mediator.Object, cancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UserCreated_UsesCreateCommand_AndAcceptsDisabledDelivery(bool enabled)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(new CreateEmailConfirmationCommand(UserId), cancellationToken))
            .ReturnsAsync(enabled
                ? Result.Ok()
                : Result.Unprocessable("Email confirmation delivery is disabled."));

        await UserCreatedHandler.Handle(
            new UserCreated(Guid.NewGuid(), Now, UserId.Value), mediator.Object, cancellationToken);

        mediator.Verify(value => value.Send(new CreateEmailConfirmationCommand(UserId), cancellationToken),
            Times.Once);
    }

    [Fact]
    public async Task Resend_WhenCommitFails_DoesNotReturnSuccess()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var user = User.Create(
            UserId,
            Now,
            EmailAddress.Create("user@example.test"),
            PasswordHash.Create("hash"),
            null,
            null,
            UserStatus.Pending,
            null,
            UserPlanIds.Demo);
        var users = new Mock<IUserCommandRepository>();
        users.Setup(value => value.FindAsync(UserId, cancellationToken)).ReturnsAsync(user);
        var unitOfWork = new Mock<IUnitOfWork>();
        unitOfWork.Setup(value => value.SaveChangesAsync(cancellationToken))
            .ThrowsAsync(new InvalidOperationException("commit failed"));
        var handler = new CreateEmailConfirmationCommandHandler(
            new Mock<IEmailConfirmationCommandRepository>().Object,
            users.Object,
            new Mock<IIntegrationEventOutbox>().Object,
            unitOfWork.Object,
            new Mock<IClock>().Object,
            Options(enabled: true));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.Handle(new CreateEmailConfirmationCommand(UserId), cancellationToken).AsTask());
    }

    [Fact]
    public async Task Resend_WhenEnqueueFails_DoesNotCommitOrReturnSuccess()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var user = User.Create(
            UserId,
            Now,
            EmailAddress.Create("user@example.test"),
            PasswordHash.Create("hash"),
            null,
            null,
            UserStatus.Pending,
            null,
            UserPlanIds.Demo);
        var users = new Mock<IUserCommandRepository>();
        users.Setup(value => value.FindAsync(UserId, cancellationToken)).ReturnsAsync(user);
        var outbox = new Mock<IIntegrationEventOutbox>();
        outbox.Setup(value => value.EnqueueAsync(It.IsAny<EmailConfirmationCreated>(), cancellationToken))
            .ThrowsAsync(new InvalidOperationException("enqueue failed"));
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var handler = new CreateEmailConfirmationCommandHandler(
            new Mock<IEmailConfirmationCommandRepository>().Object,
            users.Object,
            outbox.Object,
            unitOfWork.Object,
            new Mock<IClock>().Object,
            Options(enabled: true));

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.Handle(new CreateEmailConfirmationCommand(UserId), cancellationToken).AsTask());
        unitOfWork.Verify(value => value.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Resend_IsRegisteredWithMediator()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var user = User.Create(
            UserId,
            Now,
            EmailAddress.Create("user@example.test"),
            PasswordHash.Create("hash"),
            null,
            null,
            UserStatus.Pending,
            null,
            UserPlanIds.Demo);
        var users = new Mock<IUserCommandRepository>();
        users.Setup(value => value.FindAsync(UserId, cancellationToken)).ReturnsAsync(user);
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
            .AddSingleton(users.Object)
            .AddSingleton(new Mock<IEmailConfirmationCommandRepository>().Object)
            .AddSingleton(new Mock<IIntegrationEventOutbox>().Object)
            .AddSingleton(new Mock<IUnitOfWork>().Object)
            .AddSingleton(new Mock<IClock>().Object);
        await using var provider = services.BuildServiceProvider();

        var result = await provider.GetRequiredService<IMediator>()
            .Send(new CreateEmailConfirmationCommand(UserId), cancellationToken);

        Assert.True(result.IsSuccess);
    }

    private static CreateEmailConfirmationCommandHandler CreateHandler(bool enabled, IUserCommandRepository? users = null) =>
        new(new Mock<IEmailConfirmationCommandRepository>(MockBehavior.Strict).Object,
            users ?? new Mock<IUserCommandRepository>(MockBehavior.Strict).Object,
            new Mock<IIntegrationEventOutbox>(MockBehavior.Strict).Object,
            new Mock<IUnitOfWork>(MockBehavior.Strict).Object,
            new Mock<IClock>(MockBehavior.Strict).Object,
            Options(enabled));

    private static IOptions<EmailConfirmationOptions> Options(bool enabled) =>
        Microsoft.Extensions.Options.Options.Create(new EmailConfirmationOptions
        {
            IsEnabled = enabled,
            LifetimeInHours = 24,
            From = "no-reply@example.test",
            Uri = new Uri("https://example.test/confirm-email"),
        });
}
