using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;

using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Infrastructure;
using Beatport2Rss.Api.Infrastructure.Options;
using Beatport2Rss.Common.Domain.Users;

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
        var configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ApiDbContext"] = "Host=localhost;Database=test",
                ["RabbitMQOptions:HostName"] = "localhost",
                ["ResendOptions:ApiToken"] = "test",
                ["JwtOptions:Audience"] = "test",
                ["JwtOptions:Issuer"] = "test",
                ["JwtOptions:SigningKey"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["JwtOptions:ExpiresIn"] = "600"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        services.AddSingleton(users.Object);
        services.AddSingleton(sessions.Object);
        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<JwtOptions>>().Value;
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var key = validSignature ? System.Text.Encoding.UTF8.GetBytes(options.SigningKey) : RandomNumberGenerator.GetBytes(32);
        var token = new JwtSecurityToken(options.Issuer, options.Audience,
            [
                new Claim(JwtRegisteredClaimNames.Sub, userId.ToString()),
                new Claim(JwtRegisteredClaimNames.Sid, sessionId.ToString())
            ],
            DateTime.UtcNow.AddHours(-2),
            DateTime.UtcNow.AddHours(-1),
            new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256));
        context.Request.Headers.Authorization = $"Bearer {new JwtSecurityTokenHandler().WriteToken(token)}";

        Assert.False((await context.AuthenticateAsync()).Succeeded);
        Assert.Equal(accepted, (await context.AuthenticateAsync(JwtOptions.RefreshScheme)).Succeeded);
    }
}