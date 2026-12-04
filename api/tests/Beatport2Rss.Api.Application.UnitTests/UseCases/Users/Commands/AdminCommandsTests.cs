using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Moq;
using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Users.Commands;

public sealed class AdminCommandsTests
{
    [Theory]
    [InlineData(true, UserStatus.Pending, UserStatus.Active)]
    [InlineData(false, UserStatus.Active, UserStatus.Inactive)]
    public async Task StatusUpdate_PreservesExistingActiveFlagBehavior(
        bool active,
        UserStatus initialStatus,
        UserStatus expected)
    {
        var token = TestContext.Current.CancellationToken;
        var id = UserId.Create(Guid.NewGuid());
        var email = EmailAddress.Create("user@example.test");
        var user = User.Create(id, DateTimeOffset.UtcNow, email,
            PasswordHash.Create("hash"), null, null, initialStatus, null, UserPlanIds.Demo);
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        users.Setup(repository => repository.FindAsync(id, token)).ReturnsAsync(user);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        unitOfWork.Setup(work => work.SaveChangesAsync(token)).Returns(Task.CompletedTask);
        var handler = new UpdateUserStatusCommandHandler(users.Object, unitOfWork.Object);

        var result = await handler.Handle(new UpdateUserStatusCommand(id, active, email.Value), token);

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, user.Status);
        unitOfWork.Verify(work => work.SaveChangesAsync(token), Times.Once);
    }

    [Fact]
    public async Task AssignPlan_UpdatesAndSaves()
    {
        var token = TestContext.Current.CancellationToken;
        var id = UserId.Create(Guid.NewGuid());
        var user = User.Create(id, DateTimeOffset.UtcNow, EmailAddress.Create("user@example.com"),
            PasswordHash.Create("hash"), null, null, UserStatus.Pending, null, UserPlanIds.Demo);
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        users.Setup(x => x.FindAsync(id, token)).ReturnsAsync(user);
        users.Setup(x => x.Update(user));
        var plans = new Mock<IUserPlanQueryRepository>(MockBehavior.Strict);
        plans.Setup(x => x.ExistsAsync(UserPlanIds.HiddenUnlimited, token)).ReturnsAsync(true);
        var work = new Mock<IUnitOfWork>(MockBehavior.Strict);
        work.Setup(x => x.SaveChangesAsync(token)).Returns(Task.CompletedTask);
        var handler = new UpdateUserPlanCommandHandler(users.Object, plans.Object, work.Object);

        var result = await handler.Handle(new UpdateUserPlanCommand(id, UserPlanIds.HiddenUnlimited.Value), token);

        Assert.True(result.IsSuccess);
        Assert.Equal(UserPlanIds.HiddenUnlimited, user.UserPlanId);
        work.Verify(x => x.SaveChangesAsync(token), Times.Once);
    }

    [Fact]
    public async Task AssignPlan_RejectsMissingPlanWithoutUpdatingUser()
    {
        var token = TestContext.Current.CancellationToken;
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        var plans = new Mock<IUserPlanQueryRepository>(MockBehavior.Strict);
        plans.Setup(x => x.ExistsAsync(UserPlanIds.Demo, token)).ReturnsAsync(false);
        var work = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var handler = new UpdateUserPlanCommandHandler(users.Object, plans.Object, work.Object);

        var result = await handler.Handle(new UpdateUserPlanCommand(UserId.Create(Guid.NewGuid()), UserPlanIds.Demo.Value), token);

        Assert.True(result.IsFailed);
        users.VerifyNoOtherCalls();
        work.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AssignPlan_RejectsEmptyIdWithoutQuerying()
    {
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        var plans = new Mock<IUserPlanQueryRepository>(MockBehavior.Strict);
        var work = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var handler = new UpdateUserPlanCommandHandler(users.Object, plans.Object, work.Object);

        var result = await handler.Handle(new UpdateUserPlanCommand(UserId.Create(Guid.NewGuid()), Guid.Empty), TestContext.Current.CancellationToken);

        Assert.True(result.IsFailed);
        plans.VerifyNoOtherCalls();
        users.VerifyNoOtherCalls();
        work.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AssignPlan_RejectsMissingUser()
    {
        var token = TestContext.Current.CancellationToken;
        var id = UserId.Create(Guid.NewGuid());
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        users.Setup(x => x.FindAsync(id, token)).ReturnsAsync((User?)null);
        var plans = new Mock<IUserPlanQueryRepository>(MockBehavior.Strict);
        plans.Setup(x => x.ExistsAsync(UserPlanIds.Demo, token)).ReturnsAsync(true);
        var work = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var handler = new UpdateUserPlanCommandHandler(users.Object, plans.Object, work.Object);

        var result = await handler.Handle(new UpdateUserPlanCommand(id, UserPlanIds.Demo.Value), token);

        Assert.True(result.IsFailed);
        work.VerifyNoOtherCalls();
    }
}
