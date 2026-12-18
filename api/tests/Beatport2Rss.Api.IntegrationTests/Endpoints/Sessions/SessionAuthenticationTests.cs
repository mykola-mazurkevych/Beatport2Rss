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
using Beatport2Rss.Api.Endpoints.Sessions.Filters;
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
    [InlineData("{}", false)]
    [InlineData("""{"rememberMe":false}""", false)]
    [InlineData("""{"rememberMe":true}""", true)]
    public void CreateSession_BindsRememberMeWithDefaultFalse(string body, bool expected)
    {
        var request = JsonSerializer.Deserialize<CreateSessionRequest>(body, JsonSerializerOptions.Web)!;
        Assert.Equal(expected, request.RememberMe);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateSession_ReturnsConfiguredPolicyOnlyForRememberedLogin(bool rememberMe)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var email = EmailAddress.Create("listener@example.test");
        var userId = UserId.Create(Guid.NewGuid());
        var users = new Mock<IUserQueryRepository>();
        var sessions = new Mock<ISessionCommandRepository>();
        var services = CreateServices(overrides: new Dictionary<string, string?>
        {
            ["PersistentSessionOptions:IdleTimeoutInDays"] = "3",
            ["PersistentSessionOptions:AbsoluteLifetimeInDays"] = "10",
        });
        services.AddSingleton(users.Object);
        services.AddSingleton(sessions.Object);
        services.AddSingleton(Mock.Of<IUnitOfWork>());
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var password = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(Password.Create("password123"));
        users.Setup(value => value.FindUserAuthDetailsAsync(email, cancellationToken))
            .ReturnsAsync(new UserAuthDetailsReadModel(userId, email, password, null, null));
        Session? storedSession = null;
        sessions.Setup(value => value.AddAsync(It.IsAny<Session>(), cancellationToken))
            .Callback<Session, CancellationToken>((session, _) => storedSession = session)
            .Returns(Task.CompletedTask);

        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        var result = await mediator.Send(new CreateSessionCommand(email.Value, "password123", null, "127.0.0.1", rememberMe), cancellationToken);
        Assert.True(result.IsSuccess, string.Join(", ", result.Errors));
        Assert.NotNull(storedSession);
        var policy = result.Value.PersistentSession;
        if (rememberMe)
        {
            Assert.NotNull(policy);
            Assert.Equal(3, policy.IdleTimeoutInDays);
            Assert.Equal(storedSession.CreatedAt.AddDays(10), policy.AbsoluteExpiresAt);
            Assert.Equal(policy.AbsoluteExpiresAt, storedSession.AbsoluteExpiresAt);
        }
        else
        {
            Assert.Null(policy);
            Assert.Null(storedSession.AbsoluteExpiresAt);
        }
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void CreateSession_RejectsIncompletePolicy(bool hasAbsoluteDeadline, bool hasIdleTimeout)
    {
        var now = DateTimeOffset.UtcNow;

        Assert.Throws<ArgumentException>(() => Session.Create(
            SessionId.Create(Guid.NewGuid()),
            now,
            UserId.Create(Guid.NewGuid()),
            RefreshTokenHash.Create(new byte[32]),
            now.AddDays(30),
            null,
            null,
            absoluteExpiration: hasAbsoluteDeadline ? now.AddDays(90) : null,
            idleTimeoutInDays: hasIdleTimeout ? 30 : null));
    }

    [Theory]
    [InlineData(null, StatusCodes.Status403Forbidden)]
    [InlineData("incorrect", StatusCodes.Status403Forbidden)]
    [InlineData("web-key", StatusCodes.Status204NoContent)]
    public async Task RecordSessionActivity_RequiresTheWebCredential(string? credential, int expectedStatus)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["WebSessionActivityKey"] = "web-key" }).Build();
        var sessionId = SessionId.Create(Guid.NewGuid());
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(JwtRegisteredClaimNames.Sid, sessionId.Value.ToString())], "test")),
        };
        if (credential is not null)
        {
            context.Request.Headers["X-Web-Session-Activity-Key"] = credential;
        }

        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        if (expectedStatus == StatusCodes.Status204NoContent)
        {
            mediator.Setup(value => value.Send(new RecordSessionActivityCommand(sessionId), cancellationToken))
                .ReturnsAsync(FluentResults.Result.Ok());
        }

        var filter = new RequireWebSessionActivityKeyFilter(configuration);
        var result = await filter.InvokeAsync(
            EndpointFilterInvocationContext.Create(context),
            async _ => await RecordSessionActivityEndpointHandler.Handle(mediator.Object, context, cancellationToken));

        Assert.Equal(expectedStatus, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        mediator.VerifyAll();
    }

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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refresh_RetryAfterCommitRecoversCurrentToken_WithoutExtendingSession(bool rememberMe)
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
        var createdAt = DateTimeOffset.UtcNow;
        var session = Session.Create(
            sessionId,
            createdAt,
            userId,
            tokens.Hash(original),
            expiry,
            null,
            null,
            absoluteExpiration: rememberMe ? createdAt.AddDays(90) : null,
            idleTimeoutInDays: rememberMe ? 30 : null);
        sessions.Setup(value => value.FindAsync(sessionId, cancellationToken)).ReturnsAsync(session);

        var attempt = new UpdateSessionCommand(sessionId, original.Value, Guid.NewGuid());
        var committed = await mediator.Send(attempt, cancellationToken);
        Assert.True(committed.IsSuccess);
        var committedExpiry = session.RefreshTokenExpiresAt;
        if (rememberMe)
        {
            Assert.Equal(createdAt.AddDays(30), committedExpiry);
        }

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
        var exception = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IRefreshTokenService>);
        Assert.Contains("rotation key must", exception.Message, StringComparison.Ordinal);
    }

    private static ServiceCollection CreateServices(string? rotationKey = null, Dictionary<string, string?>? overrides = null)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ApiDbContext"] = "Host=localhost;Database=test",
                ["RabbitMQOptions:HostName"] = "localhost",
                ["ResendOptions:ApiToken"] = "test",
                ["PersistentSessionOptions:IdleTimeoutInDays"] = "30",
                ["PersistentSessionOptions:AbsoluteLifetimeInDays"] = "90",
                ["EmailConfirmationOptions:IsEnabled"] = "false",
                ["RefreshTokenOptions:RotationKey"] = rotationKey ?? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["RefreshTokenOptions:ExpiresIn"] = "3600",
                ["JwtOptions:Audience"] = "test",
                ["JwtOptions:Issuer"] = "test",
                ["JwtOptions:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["JwtOptions:ExpiresIn"] = "600",
            })
            .AddInMemoryCollection(overrides)
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddApplication(configuration);
        services.AddInfrastructure(configuration);
        return services;
    }
}
