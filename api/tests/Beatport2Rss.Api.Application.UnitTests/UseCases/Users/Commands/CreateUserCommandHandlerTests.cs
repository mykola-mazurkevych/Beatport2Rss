using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Services.Security;
using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.Users;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Users.Commands;

public sealed class CreateUserCommandHandlerTests
{
    [Fact]
    public async Task Handle_WhenCreatingUser_ShouldAssignDemoPlan()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var createdAt = new DateTimeOffset(2026, 11, 30, 0, 0, 0, TimeSpan.Zero);
        User? createdUser = null;
        var clock = new Mock<IClock>(MockBehavior.Strict);
        clock.Setup(value => value.UtcNow)
            .Returns(createdAt);
        var passwordHasher = new Mock<IPasswordHasher>(MockBehavior.Strict);
        passwordHasher.Setup(hasher => hasher.Hash(It.IsAny<Password>()))
            .Returns(PasswordHash.Create("hashed-password"));
        var userCommandRepository = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        userCommandRepository.Setup(repository => repository.ExistsAsync(
                It.IsAny<EmailAddress>(),
                cancellationToken))
            .ReturnsAsync(false);
        userCommandRepository.Setup(repository => repository.AddAsync(
                It.IsAny<User>(),
                cancellationToken))
            .Callback<User, CancellationToken>((user, _) => createdUser = user)
            .Returns(Task.CompletedTask);
        var integrationEventOutbox = new Mock<IIntegrationEventOutbox>(MockBehavior.Strict);
        integrationEventOutbox.Setup(outbox => outbox.EnqueueAsync(
                It.IsAny<UserCreated>(),
                cancellationToken))
            .Returns(Task.CompletedTask);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        unitOfWork.Setup(work => work.SaveChangesAsync(cancellationToken))
            .Returns(Task.CompletedTask);

        var handler = new CreateUserCommandHandler(
            clock.Object,
            passwordHasher.Object,
            userCommandRepository.Object,
            integrationEventOutbox.Object,
            unitOfWork.Object);

        var result = await handler.Handle(
            new CreateUserCommand("user@example.com", "validpassword123", null, null, null),
            cancellationToken);

        Assert.True(result.IsSuccess);
        Assert.NotNull(createdUser);
        Assert.Equal(UserPlanIds.Demo, createdUser.UserPlanId);
    }
}
