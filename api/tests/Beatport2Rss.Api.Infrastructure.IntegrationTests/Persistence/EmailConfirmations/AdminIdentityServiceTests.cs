using System.IdentityModel.Tokens.Jwt;

using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Options;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Api.Infrastructure.Services.Security;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

using Microsoft.EntityFrameworkCore;
using OptionsFactory = Microsoft.Extensions.Options.Options;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.IntegrationTests.Persistence.EmailConfirmations;

public sealed class AdminIdentityServiceTests
{
    [Theory]
    [InlineData(UserStatus.Pending)]
    [InlineData(UserStatus.Active)]
    [InlineData(UserStatus.Inactive)]
    public async Task AdministratorRequiresConfirmationOfCurrentEmailRegardlessOfStatus(UserStatus status)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UtcNow;
        var userId = UserId.Create(Guid.NewGuid());
        var otherUserId = UserId.Create(Guid.NewGuid());
        var email = EmailAddress.Create("admin@example.test");
        var otherEmail = EmailAddress.Create("old@example.test");
        await using var context = new ApiDbContext(new DbContextOptionsBuilder<ApiDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var user = User.Create(userId, now, email, PasswordHash.Create("hash"), null, null, status, null, UserPlanIds.Demo);
        context.Users.Add(user);
        var otherUserConfirmation = EmailConfirmation.Create(EmailConfirmationId.Create(Guid.NewGuid()), now, otherUserId, email, now.AddHours(1));
        otherUserConfirmation.Confirm(now);
        var oldConfirmation = EmailConfirmation.Create(EmailConfirmationId.Create(Guid.NewGuid()), now, userId, otherEmail, now.AddHours(1));
        oldConfirmation.Confirm(now);
        var pendingConfirmation = EmailConfirmation.Create(EmailConfirmationId.Create(Guid.NewGuid()), now, userId, email, now.AddHours(1));
        context.EmailConfirmations.AddRange(otherUserConfirmation, oldConfirmation, pendingConfirmation);
        await context.SaveChangesAsync(cancellationToken);
        var service = new AdminIdentityService(context, OptionsFactory.Create(new AdminOptions { EmailAddress = "ADMIN@example.test" }));

        Assert.False(await service.IsAdministratorAsync(userId, cancellationToken));
        pendingConfirmation.Confirm(now);
        await context.SaveChangesAsync(cancellationToken);
        Assert.True(await service.IsAdministratorAsync(userId, cancellationToken));

        user.UpdateEmailAddress(otherEmail);
        await context.SaveChangesAsync(cancellationToken);
        Assert.False(await service.IsAdministratorAsync(userId, cancellationToken));
        Assert.False(await new AdminIdentityService(context, OptionsFactory.Create(new AdminOptions()))
            .IsAdministratorAsync(userId, cancellationToken));
        Assert.False(await service.IsAdministratorAsync(UserId.Create(Guid.NewGuid()), cancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void JwtContainsAdministratorClaimOnlyForQualifiedUser(bool isAdministrator)
    {
        var service = new JwtService(new FixedClock(), OptionsFactory.Create(new JwtOptions
        {
            Issuer = "example.test",
            Audience = "example.test",
            SigningKey = "a-signing-key-with-at-least-32-characters",
            ExpiresIn = 300,
        }));
        var details = new UserAuthDetailsReadModel(UserId.Create(Guid.NewGuid()), EmailAddress.Create("admin@example.test"), PasswordHash.Create("hash"), null, null);
        var (token, _) = service.Generate(details, SessionId.Create(Guid.NewGuid()), isAdministrator);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token.Value);

        var claim = jwt.Claims.SingleOrDefault(claim => claim.Type == "administrator");
        Assert.Equal(isAdministrator ? "true" : null, claim?.Value);
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
        public DateOnly UtcToday => DateOnly.FromDateTime(UtcNow.UtcDateTime);
    }
}
