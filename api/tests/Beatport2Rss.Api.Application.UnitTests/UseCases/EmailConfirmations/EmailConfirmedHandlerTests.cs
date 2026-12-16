using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.IntegrationEvents;
using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;

using FluentResults;

using Mediator;

using Microsoft.EntityFrameworkCore;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.EmailConfirmations;

public sealed class EmailConfirmedHandlerTests
{
    [Fact]
    public async Task Cascade_DispatchesTypedStatusCommandAndPreservesExactEmail()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var message = new EmailConfirmed(Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), "User@example.test");
        var user = User.Create(
            UserId.Create(message.UserId),
            message.OccurredAt,
            EmailAddress.Create(message.EmailAddress),
            PasswordHash.Create("hash"),
            null,
            null,
            UserStatus.Pending,
            null,
            UserPlanIds.Demo);
        var repository = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        repository.Setup(value => value.FindAsync(UserId.Create(message.UserId), cancellationToken)).ReturnsAsync(user);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        unitOfWork.Setup(value => value.SaveChangesAsync(cancellationToken)).Returns(Task.CompletedTask);
        var commandHandler = new UpdateUserStatusCommandHandler(repository.Object, unitOfWork.Object, Mock.Of<ISessionCommandRepository>(), Mock.Of<IDatabaseTransaction>());
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(It.IsAny<UpdateUserStatusCommand>(), cancellationToken))
            .Returns((UpdateUserStatusCommand command, CancellationToken token) => commandHandler.Handle(command, token));

        await EmailConfirmedHandler.Handle(message, mediator.Object, cancellationToken);

        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
        Assert.Equal(UserStatus.Active, user.Status);
        unitOfWork.Verify(value => value.SaveChangesAsync(cancellationToken), Times.Once);
        mediator.Verify(
            value => value.Send(
                It.Is<UpdateUserStatusCommand>(command =>
                    command.UserId == user.Id && command.IsActive &&
                    command.EmailAddress == message.EmailAddress),
                cancellationToken),
            Times.Once);
    }

    [Theory]
    [InlineData(false, "user@example.test", UserStatus.Pending)]
    [InlineData(true, "other@example.test", UserStatus.Pending)]
    [InlineData(true, "user@example.test", UserStatus.Active)]
    public async Task ExpectedTerminalResult_CompletesWithoutRetry(
        bool userExists,
        string currentEmail,
        UserStatus status)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var message = new EmailConfirmed(Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), "user@example.test");
        var user = userExists
            ? User.Create(
                UserId.Create(message.UserId),
                message.OccurredAt,
                EmailAddress.Create(currentEmail),
                PasswordHash.Create("hash"),
                null,
                null,
                status,
                null,
                UserPlanIds.Demo)
            : null;
        var repository = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        repository.Setup(value => value.FindAsync(UserId.Create(message.UserId), cancellationToken)).ReturnsAsync(user);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var commandHandler = new UpdateUserStatusCommandHandler(repository.Object, unitOfWork.Object, Mock.Of<ISessionCommandRepository>(), Mock.Of<IDatabaseTransaction>());
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(It.IsAny<UpdateUserStatusCommand>(), cancellationToken))
            .Returns((UpdateUserStatusCommand command, CancellationToken token) => commandHandler.Handle(command, token));

        await EmailConfirmedHandler.Handle(message, mediator.Object, cancellationToken);

        repository.VerifyAll();
        unitOfWork.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task FailedResult_CurrentlyCompletesWithoutRetry()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(It.IsAny<UpdateUserStatusCommand>(), cancellationToken))
            .ReturnsAsync(Result.Fail("Unexpected failure."));

        await EmailConfirmedHandler.Handle(
            new EmailConfirmed(Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), "user@example.test"),
            mediator.Object,
            cancellationToken);

        mediator.Verify(value => value.Send(It.IsAny<UpdateUserStatusCommand>(), cancellationToken), Times.Once);
    }

    [Fact]
    public async Task ConcurrencyException_IsPropagatedToWolverine()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var failure = new DbUpdateConcurrencyException("The user was changed concurrently.");
        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(It.IsAny<UpdateUserStatusCommand>(), cancellationToken))
            .ThrowsAsync(failure);

        var thrown = await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => EmailConfirmedHandler.Handle(
            new EmailConfirmed(Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid(), "user@example.test"),
            mediator.Object,
            cancellationToken));

        Assert.Same(failure, thrown);
    }
}
