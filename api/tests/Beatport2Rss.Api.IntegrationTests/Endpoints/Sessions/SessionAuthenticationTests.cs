using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;

using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Services.Security;
using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Application.UseCases.Sessions.Commands;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Endpoints.Sessions.Handlers;
using Beatport2Rss.Api.Endpoints.Sessions.Requests;
using Beatport2Rss.Api.Infrastructure;
using Beatport2Rss.Api.Infrastructure.Options;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;

using Mediator;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.IntegrationTests.Endpoints.Sessions;

public sealed class SessionAuthenticationTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"rotationId":null}""")]
    [InlineData("""{"rotationId":"00000000-0000-0000-0000-000000000000"}""")]
    public async Task Refresh_RequiresRotationIdBeforeLoadingSession(string body)
    {
        var services = CreateServices();
        var sessions = new Mock<ISessionCommandRepository>(MockBehavior.Strict);
        services.AddSingleton(sessions.Object);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var context = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sid, Guid.NewGuid().ToString())], "test")),
        };
        var tokens = scope.ServiceProvider.GetRequiredService<IRefreshTokenService>();
        var request = JsonSerializer.Deserialize<UpdateSessionRequest>(body, JsonSerializerOptions.Web)!;
        var result = await UpdateCurrentSessionEndpointHandler.Handle(
            request with { RefreshToken = tokens.Generate().RefreshToken.Value },
            scope.ServiceProvider.GetRequiredService<IMediator>(),
            context,
            TestContext.Current.CancellationToken);

        Assert.Equal(StatusCodes.Status400BadRequest, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        sessions.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    public async Task ExpiredToken_OnlyAcceptedForRefreshWithValidSignatureAndLiveSession(
        bool validSignature, bool active, bool accepted)
    {
        var userId = UserId.Create(Guid.NewGuid());
        var sessionId = SessionId.Create(Guid.NewGuid());
        var users = new Mock<IUserQueryRepository>();
        users.Setup(value => value.ExistsAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var sessions = new Mock<ISessionQueryRepository>();
        sessions.Setup(value => value.ExistsAsync(userId, sessionId, It.IsAny<CancellationToken>())).ReturnsAsync(active);
        var services = CreateServices();
        services.AddSingleton(users.Object);
        services.AddSingleton(sessions.Object);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<JwtOptions>>().Value;
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var key = validSignature ? System.Text.Encoding.UTF8.GetBytes(options.SigningKey) : RandomNumberGenerator.GetBytes(32);
        var token = new JwtSecurityToken(
            options.Issuer,
            options.Audience,
            [
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim(JwtRegisteredClaimNames.Sid, sessionId.ToString()),
            ],
            DateTime.UtcNow.AddHours(-2),
            DateTime.UtcNow.AddHours(-1),
            new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256));
        context.Request.Headers.Authorization = $"Bearer {new JwtSecurityTokenHandler().WriteToken(token)}";

        Assert.False((await context.AuthenticateAsync()).Succeeded);
        Assert.Equal(accepted, (await context.AuthenticateAsync(JwtOptions.RefreshScheme)).Succeeded);
    }

    [Fact]
    public async Task Refresh_RetryAfterCommitRecoversCurrentToken_WithoutExtendingSession()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var userId = UserId.Create(Guid.NewGuid());
        var sessionId = SessionId.Create(Guid.NewGuid());
        var users = new Mock<IUserQueryRepository>();
        users.Setup(value => value.LoadUserAuthDetailsAsync(userId, cancellationToken))
            .ReturnsAsync(new UserAuthDetailsReadModel(userId, EmailAddress.Create("user@example.test"), PasswordHash.Create("hash"), null, null));
        var sessions = new Mock<ISessionCommandRepository>();
        var unitOfWork = new Mock<IUnitOfWork>();
        var services = CreateServices();
        services.AddSingleton(users.Object);
        services.AddSingleton(sessions.Object);
        services.AddSingleton(unitOfWork.Object);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var tokens = scope.ServiceProvider.GetRequiredService<IRefreshTokenService>();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var (original, expiry) = tokens.Generate();
        var session = Session.Create(sessionId, DateTimeOffset.UtcNow, userId, tokens.Hash(original), expiry, null, null);
        sessions.Setup(value => value.LoadAsync(sessionId, cancellationToken)).ReturnsAsync(session);

        var attempt = new UpdateSessionCommand(sessionId, original.Value, Guid.NewGuid());
        var committed = await mediator.Send(attempt, cancellationToken);
        Assert.True(committed.IsSuccess);
        var committedExpiry = session.RefreshTokenExpiresAt;
        var retry = await mediator.Send(attempt, cancellationToken);
        Assert.True(retry.IsSuccess);
        Assert.NotEqual(original, retry.Value.RefreshToken);
        Assert.Equal(committed.Value.RefreshToken, retry.Value.RefreshToken);
        Assert.Equal(tokens.Hash(retry.Value.RefreshToken), session.RefreshTokenHash);
        Assert.Equal(committedExpiry, session.RefreshTokenExpiresAt);
        unitOfWork.Verify(value => value.SaveChangesAsync(cancellationToken), Times.Once);
        sessions.Verify(value => value.Delete(session), Times.Never);

        var replay = await mediator.Send(attempt with { RotationId = Guid.NewGuid() }, cancellationToken);
        Assert.True(replay.IsFailed);
        sessions.Verify(value => value.Delete(session), Times.Once);
    }

    [Fact]
    public async Task Refresh_RotationDependsOnRotationKeyAndNotJwtSigningKey()
    {
        var rotationKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var sessionId = SessionId.Create(Guid.NewGuid());
        var rotationId = Guid.NewGuid();
        await using var first = CreateServices(rotationKey).BuildServiceProvider();
        await using var otherJwtKey = CreateServices(rotationKey).BuildServiceProvider();
        await using var otherRotationKey = CreateServices().BuildServiceProvider();
        var current = first.GetRequiredService<IRefreshTokenService>().Generate().RefreshToken;

        RefreshToken Rotate(IServiceProvider provider) =>
            provider.GetRequiredService<IRefreshTokenService>().Rotate(sessionId, current, rotationId).RefreshToken;

        var expected = Rotate(first);
        Assert.Equal(expected, Rotate(otherJwtKey));
        Assert.NotEqual(expected, Rotate(otherRotationKey));
    }

    [Theory]
    [InlineData("")]
    [InlineData("too-short")]
    public async Task Refresh_RejectsInvalidRotationKey(string key)
    {
        await using var provider = CreateServices(key).BuildServiceProvider();
        var exception = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IRefreshTokenService>());
        Assert.Contains("rotation key must", exception.Message, StringComparison.Ordinal);
    }

    private static ServiceCollection CreateServices(string? rotationKey = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ApiDbContext"] = "Host=localhost;Database=test",
                ["RabbitMQOptions:HostName"] = "localhost",
                ["ResendOptions:ApiToken"] = "test",
                ["EmailConfirmationOptions:IsEnabled"] = "false",
                ["RefreshTokenOptions:RotationKey"] = rotationKey ?? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["RefreshTokenOptions:ExpiresIn"] = "3600",
                ["JwtOptions:Audience"] = "test",
                ["JwtOptions:Issuer"] = "test",
                ["JwtOptions:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["JwtOptions:ExpiresIn"] = "600",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication(configuration);
        services.AddInfrastructure(configuration);
        return services;
    }
}
