using Beatport2Rss.Api.Application.Behaviors;
using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Mediator;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.Behaviors;

public sealed class RequireUserBehaviorTests
{
    [Theory]
    [InlineData(UserStatus.Pending)]
    [InlineData(UserStatus.Active)]
    public async Task Handle_WhenUserIsAllowed_ShouldCallNext(UserStatus status)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var message = new TestMessage(UserId.Create(Guid.NewGuid()));
        var repository = new Mock<IUserQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.LoadUserStatusDetailsAsync(message.UserId, cancellationToken))
            .ReturnsAsync(new UserStatusDetailsReadModel(status));
        var expectedResult = Result.Ok();
        var nextCalls = 0;

        var result = await new TestBehavior(repository.Object)
            .Handle(
                message,
                (actualMessage, actualToken) =>
                {
                    nextCalls++;
                    Assert.Same(message, actualMessage);
                    Assert.Equal(cancellationToken, actualToken);
                    return new ValueTask<Result>(expectedResult);
                },
                cancellationToken);

        Assert.Same(expectedResult, result);
        Assert.Equal(1, nextCalls);
    }

    [Fact]
    public async Task Handle_WhenUserIsInactive_ShouldReturnForbiddenWithoutCallingNext()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var message = new TestMessage(UserId.Create(Guid.NewGuid()));
        var repository = new Mock<IUserQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.LoadUserStatusDetailsAsync(message.UserId, cancellationToken))
            .ReturnsAsync(new UserStatusDetailsReadModel(UserStatus.Inactive));
        var nextCalls = 0;

        var result = await new TestBehavior(repository.Object)
            .Handle(
                message,
                (_, _) =>
                {
                    nextCalls++;
                    return new ValueTask<Result>(Result.Ok());
                },
                cancellationToken);

        Assert.True(result.IsFailed);
        Assert.IsType<ForbiddenError>(Assert.Single(result.Errors));
        Assert.Equal(0, nextCalls);
    }

    [Theory]
    [InlineData(UserStatus.Pending)]
    [InlineData(UserStatus.Active)]
    public async Task HandleWithResponse_WhenUserIsAllowed_ShouldCallNext(UserStatus status)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var message = new TestMessage(UserId.Create(Guid.NewGuid()));
        var repository = new Mock<IUserQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.LoadUserStatusDetailsAsync(message.UserId, cancellationToken))
            .ReturnsAsync(new UserStatusDetailsReadModel(status));
        var expectedResult = Result.Ok("response");
        var nextCalls = 0;

        var result = await new TestResponseBehavior(repository.Object)
            .Handle(
                message,
                (actualMessage, actualToken) =>
                {
                    nextCalls++;
                    Assert.Same(message, actualMessage);
                    Assert.Equal(cancellationToken, actualToken);
                    return new ValueTask<Result<string>>(expectedResult);
                },
                cancellationToken);

        Assert.Same(expectedResult, result);
        Assert.Equal(1, nextCalls);
    }

    [Fact]
    public async Task HandleWithResponse_WhenUserIsInactive_ShouldReturnForbiddenWithoutCallingNext()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var message = new TestMessage(UserId.Create(Guid.NewGuid()));
        var repository = new Mock<IUserQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.LoadUserStatusDetailsAsync(message.UserId, cancellationToken))
            .ReturnsAsync(new UserStatusDetailsReadModel(UserStatus.Inactive));
        var nextCalls = 0;

        var result = await new TestResponseBehavior(repository.Object)
            .Handle(
                message,
                (_, _) =>
                {
                    nextCalls++;
                    return new ValueTask<Result<string>>(Result.Ok("response"));
                },
                cancellationToken);

        Assert.True(result.IsFailed);
        Assert.IsType<ForbiddenError>(Assert.Single(result.Errors));
        Assert.Equal(0, nextCalls);
    }

    private sealed record TestMessage(UserId UserId) : IMessage, IRequireActiveUser;

    private sealed class TestBehavior(IUserQueryRepository repository)
        : RequireUserBehavior<TestMessage, Result>(repository);

    private sealed class TestResponseBehavior(IUserQueryRepository repository)
        : RequireUserBehavior<TestMessage, Result<string>, string>(repository);
}
