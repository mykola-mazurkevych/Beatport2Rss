using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Services.Security;
using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;

using Moq;
using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Users.Commands;

public sealed class UpdateUserEmailAddressCommandHandlerTests
{
    [Theory]
    [InlineData(true, "new@example.test", false)]
    [InlineData(true, "ADMIN@example.test", true)]
    [InlineData(false, "new@example.test", true)]
    public async Task Handle_ProtectsAdministratorButAllowsOtherChanges(bool isAdmin, string newEmail, bool success)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var userId = UserId.Create(Guid.NewGuid());
        var originalEmail = EmailAddress.Create("admin@example.test");
        var user = User.Create(userId, DateTimeOffset.UtcNow, originalEmail, PasswordHash.Create("hash"), null, null, UserStatus.Active, null, UserPlanIds.Demo);
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        users.Setup(repository => repository.LoadAsync(userId, cancellationToken)).ReturnsAsync(user);
        var identity = new Mock<IAdminIdentityService>(MockBehavior.Strict);
        var work = new Mock<IUnitOfWork>(MockBehavior.Strict);
        if (originalEmail != EmailAddress.Create(newEmail))
        {
            identity.Setup(service => service.IsAdministratorAsync(userId, cancellationToken)).ReturnsAsync(isAdmin);
            if (!isAdmin)
            {
                users.Setup(repository => repository.ExistsExceptAsync(It.IsAny<EmailAddress>(), userId, cancellationToken)).ReturnsAsync(false);
                users.Setup(repository => repository.Update(user));
                work.Setup(unit => unit.SaveChangesAsync(cancellationToken)).Returns(Task.CompletedTask);
            }
        }

        var result = await new UpdateUserEmailAddressCommandHandler(users.Object, identity.Object, work.Object)
            .Handle(new UpdateUserEmailAddressCommand(userId, newEmail), cancellationToken);

        Assert.Equal(success, result.IsSuccess);
        Assert.Equal(success ? EmailAddress.Create(newEmail) : originalEmail, user.EmailAddress);
        users.Verify(repository => repository.Update(It.IsAny<User>()), Times.Exactly(!isAdmin && originalEmail != EmailAddress.Create(newEmail) ? 1 : 0));
    }
}
