using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Common.FluentResults.Extensions;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Users.Commands;

public sealed class UpdateUserStatusCommandHandlerTests
{
    [Theory]
    [InlineData(UserStatus.Pending, "User@example.test", true)]
    [InlineData(UserStatus.Pending, "user@example.test", true)]
    [InlineData(UserStatus.Pending, "USER@EXAMPLE.TEST", true)]
    [InlineData(UserStatus.Pending, "other@example.test", false)]
    [InlineData(UserStatus.Active, "User@example.test", false)]
    public async Task Activation_HandlesPendingActiveAndMismatchedEmail(
        UserStatus initialStatus,
        string currentEmail,
        bool activates)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var userId = UserId.Create(Guid.NewGuid());
        const string email = "User@example.test";
        var user = User.Create(
            userId,
            DateTimeOffset.UtcNow,
            EmailAddress.Create(currentEmail),
            PasswordHash.Create("hash"),
            null,
            null,
            initialStatus,
            null,
            UserPlanIds.Demo);
        var repository = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        repository.Setup(value => value.FindAsync(userId, cancellationToken)).ReturnsAsync(user);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        if (activates)
        {
            unitOfWork.Setup(value => value.SaveChangesAsync(cancellationToken)).Returns(Task.CompletedTask);
        }

        var handler = new UpdateUserStatusCommandHandler(repository.Object, unitOfWork.Object, Mock.Of<ISessionCommandRepository>(), Mock.Of<IDatabaseTransaction>());

        var result = await handler.Handle(new UpdateUserStatusCommand(userId, true, email), cancellationToken);

        Assert.Equal(activates, result.IsSuccess);
        Assert.Equal(!activates, result.IsUnprocessable);
        Assert.Equal(activates ? UserStatus.Active : initialStatus, user.Status);
        Assert.True((await handler.Handle(new UpdateUserStatusCommand(userId, true, email), cancellationToken)).IsUnprocessable);
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
        unitOfWork.Verify(value => value.SaveChangesAsync(cancellationToken), activates ? Times.Once() : Times.Never());
        unitOfWork.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task StatusUpdate_MissingUserReturnsNotFound()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var userId = UserId.Create(Guid.NewGuid());
        var repository = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        repository.Setup(value => value.FindAsync(userId, cancellationToken)).ReturnsAsync((User?)null);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var handler = new UpdateUserStatusCommandHandler(repository.Object, unitOfWork.Object, Mock.Of<ISessionCommandRepository>(), Mock.Of<IDatabaseTransaction>());

        var result = await handler.Handle(
            new UpdateUserStatusCommand(userId, true, "user@example.test"), cancellationToken);

        Assert.IsType<NotFoundError>(Assert.Single(result.Errors));
        unitOfWork.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(UserStatus.Pending, "User@example.test", false)]
    [InlineData(UserStatus.Active, "user@example.test", true)]
    [InlineData(UserStatus.Inactive, "User@example.test", false)]
    [InlineData(UserStatus.Active, "other@example.test", false)]
    public async Task Deactivation_RequiresMatchingEmailAndActiveUser(
        UserStatus initialStatus,
        string currentEmail,
        bool updates)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var userId = UserId.Create(Guid.NewGuid());
        var user = User.Create(
            userId,
            DateTimeOffset.UtcNow,
            EmailAddress.Create(currentEmail),
            PasswordHash.Create("hash"),
            null,
            null,
            initialStatus,
            null,
            UserPlanIds.Demo);
        var repository = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        repository.Setup(value => value.FindForUpdateAsync(userId, cancellationToken)).ReturnsAsync(user);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var sessions = new Mock<ISessionCommandRepository>(MockBehavior.Strict);
        var transaction = new Mock<IDatabaseTransaction>(MockBehavior.Strict);
        transaction.Setup(value => value.ExecuteAsync(It.IsAny<Func<Task<FluentResults.Result>>>(), cancellationToken))
            .Returns((Func<Task<FluentResults.Result>> operation, CancellationToken _) => operation());
        if (updates)
        {
            unitOfWork.Setup(value => value.SaveChangesAsync(cancellationToken)).Returns(Task.CompletedTask);
            sessions.Setup(value => value.DeleteAsync(It.IsAny<System.Linq.Expressions.Expression<Func<Beatport2Rss.Api.Domain.Sessions.Session, bool>>>(), cancellationToken))
                .Returns(Task.CompletedTask);
        }

        var handler = new UpdateUserStatusCommandHandler(repository.Object, unitOfWork.Object, sessions.Object, transaction.Object);

        var result = await handler.Handle(
            new UpdateUserStatusCommand(userId, false, "User@example.test"), cancellationToken);

        Assert.Equal(updates, result.IsSuccess);
        Assert.Equal(!updates, result.IsUnprocessable);
        Assert.Equal(updates ? UserStatus.Inactive : initialStatus, user.Status);
        repository.VerifyAll();
        repository.VerifyNoOtherCalls();
        unitOfWork.VerifyAll();
        sessions.VerifyAll();
    }

    [Fact]
    public async Task Activation_PropagatesPersistenceFailure()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var userId = UserId.Create(Guid.NewGuid());
        var email = EmailAddress.Create("user@example.test");
        var failure = new InvalidOperationException("Persistence failed.");
        var user = User.Create(
            userId,
            DateTimeOffset.UtcNow,
            email,
            PasswordHash.Create("hash"),
            null,
            null,
            UserStatus.Pending,
            null,
            UserPlanIds.Demo);
        var repository = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        repository.Setup(value => value.FindAsync(userId, cancellationToken)).ReturnsAsync(user);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        unitOfWork.Setup(value => value.SaveChangesAsync(cancellationToken)).ThrowsAsync(failure);
        var handler = new UpdateUserStatusCommandHandler(repository.Object, unitOfWork.Object, Mock.Of<ISessionCommandRepository>(), Mock.Of<IDatabaseTransaction>());

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(async () => await handler.Handle(
            new UpdateUserStatusCommand(userId, true, email.Value), cancellationToken));

        Assert.Same(failure, thrown);
        unitOfWork.Verify(value => value.SaveChangesAsync(cancellationToken), Times.Once);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("invalid", false)]
    [InlineData("user@example.test", true)]
    public async Task Validator_RequiresValidEmailAddress(string emailAddress, bool isValid)
    {
        var validator = new UpdateUserStatusCommandValidator();
        var command = new UpdateUserStatusCommand(UserId.Create(Guid.NewGuid()), true, emailAddress);

        var result = await validator.ValidateAsync(command, TestContext.Current.CancellationToken);

        Assert.Equal(isValid, result.IsValid);
        if (!isValid)
        {
            Assert.Equal(nameof(UpdateUserStatusCommand.EmailAddress), Assert.Single(result.Errors).PropertyName);
        }
    }
}
