using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Services.Security;
using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Application.UseCases.Sessions.Commands;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Moq;
using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Sessions;

public sealed class SessionAdministratorClaimTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task LoginAndRefreshUseCurrentServerSideAdministratorIdentity(bool loginIsAdmin, bool refreshIsAdmin)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var userId = UserId.Create(Guid.NewGuid());
        var email = EmailAddress.Create("user@example.test");
        var hash = PasswordHash.Create("hash");
        var details = new UserAuthDetailsReadModel(userId, email, hash, null, null);
        var refresh = RefreshToken.Create(new string('a', RefreshToken.Length));
        var refreshHash = RefreshTokenHash.Create([1, 2, 3]);
        var sessionId = SessionId.Create(Guid.NewGuid());
        var session = Session.Create(sessionId, now, userId, refreshHash, now.AddHours(1), null, null);
        var users = new Mock<IUserQueryRepository>(MockBehavior.Strict);
        users.Setup(repository => repository.FindUserAuthDetailsAsync(email, cancellationToken)).ReturnsAsync(details);
        users.Setup(repository => repository.LoadUserAuthDetailsAsync(userId, cancellationToken)).ReturnsAsync(details);
        var identity = new Mock<IAdminIdentityService>(MockBehavior.Strict);
        identity.SetupSequence(service => service.IsAdministratorAsync(userId, cancellationToken))
            .ReturnsAsync(loginIsAdmin)
            .ReturnsAsync(refreshIsAdmin);
        var tokens = new Mock<IAccessTokenService>(MockBehavior.Strict);
        tokens.Setup(service => service.Generate(details, It.IsAny<SessionId>(), It.IsAny<bool>()))
            .Returns((AccessToken.Bearer("token"), 300));
        var refreshTokens = new Mock<IRefreshTokenService>(MockBehavior.Strict);
        refreshTokens.Setup(service => service.Generate()).Returns((refresh, now.AddHours(1)));
        refreshTokens.Setup(service => service.Hash(refresh)).Returns(refreshHash);
        var hasher = new Mock<IPasswordHasher>(MockBehavior.Strict);
        hasher.Setup(service => service.Verify(It.IsAny<Password>(), hash)).Returns(true);
        var sessions = new Mock<ISessionCommandRepository>(MockBehavior.Strict);
        sessions.Setup(repository => repository.AddAsync(It.IsAny<Session>(), cancellationToken)).Returns(Task.CompletedTask);
        sessions.Setup(repository => repository.LoadAsync(sessionId, cancellationToken)).ReturnsAsync(session);
        sessions.Setup(repository => repository.Update(session));
        var work = new Mock<IUnitOfWork>(MockBehavior.Strict);
        work.Setup(unit => unit.SaveChangesAsync(cancellationToken)).Returns(Task.CompletedTask);
        var clock = new Mock<IClock>(MockBehavior.Strict);
        clock.Setup(value => value.UtcNow).Returns(now);

        var login = await new CreateSessionCommandHandler(tokens.Object, identity.Object, clock.Object, refreshTokens.Object, hasher.Object, sessions.Object, users.Object, work.Object)
            .Handle(new CreateSessionCommand(email.Value, "validpassword123", null, null), cancellationToken);
        var renewed = await new UpdateSessionCommandHandler(clock.Object, tokens.Object, identity.Object, refreshTokens.Object, sessions.Object, users.Object, work.Object)
            .Handle(new UpdateSessionCommand(sessionId, refresh.Value), cancellationToken);

        Assert.True(login.IsSuccess);
        Assert.True(renewed.IsSuccess);
        identity.Verify(service => service.IsAdministratorAsync(userId, cancellationToken), Times.Exactly(2));
        tokens.Verify(service => service.Generate(details, It.IsAny<SessionId>(), loginIsAdmin), Times.Once);
        tokens.Verify(service => service.Generate(details, sessionId, refreshIsAdmin), Times.Once);
    }
}
