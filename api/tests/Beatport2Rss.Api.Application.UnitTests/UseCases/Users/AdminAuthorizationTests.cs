using System.Security.Claims;
using Beatport2Rss.Api;
using Beatport2Rss.Api.Endpoints.Users;
using Beatport2Rss.Api.Infrastructure;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Users;

public sealed class AdminAuthorizationTests
{
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, null, false)]
    [InlineData(true, "false", false)]
    [InlineData(false, "true", false)]
    [InlineData(true, "true", true)]
    public async Task AdministratorPolicy_RequiresAuthenticatedAdminClaim(bool authenticated, string? claim, bool allowed)
    {
        var id = UserId.Create(Guid.NewGuid());
        var user = User.Create(id, DateTimeOffset.UtcNow, EmailAddress.Create("user@example.com"),
            PasswordHash.Create("hash"), null, null, UserStatus.Active, null, UserPlanIds.Demo);
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        users.Setup(x => x.FindAsync(id, CancellationToken.None)).ReturnsAsync(user);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAdministratorAuthorization();
        services.AddSingleton(users.Object);
        await using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, id.ToString()) };
        if (claim is not null)
        {
            claims.Add(new Claim("administrator", claim));
        }
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "test" : null));

        var result = await authorization.AuthorizeAsync(principal, null, "Administrator");

        Assert.Equal(allowed, result.Succeeded);
        users.Verify(x => x.FindAsync(id, CancellationToken.None), allowed ? Times.Once : Times.Never);
    }

    [Theory]
    [InlineData(UserStatus.Pending, true)]
    [InlineData(UserStatus.Active, true)]
    [InlineData(UserStatus.Inactive, false)]
    public async Task AdministratorPolicy_ChecksCurrentStatus(UserStatus status, bool allowed)
    {
        var id = UserId.Create(Guid.NewGuid());
        var user = User.Create(id, DateTimeOffset.UtcNow, EmailAddress.Create("admin@example.com"),
            PasswordHash.Create("hash"), null, null, status, null, UserPlanIds.Demo);
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        users.Setup(x => x.FindAsync(id, CancellationToken.None)).ReturnsAsync(user);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAdministratorAuthorization();
        services.AddSingleton(users.Object);
        await using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim("administrator", "true")], "test"));

        var result = await authorization.AuthorizeAsync(principal, null, "Administrator");

        Assert.Equal(allowed, result.Succeeded);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    public async Task AdministratorPolicy_RejectsMissingOrInvalidUserId(string? id)
    {
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAdministratorAuthorization();
        services.AddSingleton(users.Object);
        await using var provider = services.BuildServiceProvider();
        var claims = new List<Claim> { new("administrator", "true") };
        if (id is not null)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, id));
        }

        var result = await provider.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(new ClaimsPrincipal(new ClaimsIdentity(claims, "test")), null, "Administrator");
        Assert.False(result.Succeeded);
        users.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AdministratorPolicy_RejectsDeletedUser()
    {
        var id = UserId.Create(Guid.NewGuid());
        var users = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        users.Setup(x => x.FindAsync(id, CancellationToken.None)).ReturnsAsync((User?)null);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAdministratorAuthorization();
        services.AddSingleton(users.Object);
        await using var provider = services.BuildServiceProvider();
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, id.ToString()), new Claim("administrator", "true")], "test"));
        Assert.False((await provider.GetRequiredService<IAuthorizationService>()
            .AuthorizeAsync(principal, null, "Administrator")).Succeeded);
    }

    [Fact]
    public async Task AdministrativeEndpoints_RequireAdministratorPolicy()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddApiVersioning();
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(Mock.Of<IMediator>());
        await using var app = builder.Build();
        var versions = app.NewApiVersionSet().HasApiVersion(ApiVersionsContainer.V1).Build();
        app.BuildUserEndpoints(versions).BuildUserPlanEndpoints(versions);

        var endpoints = ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>().ToArray();
        foreach (var (method, path) in new[]
        {
            ("GET", "/users"), ("GET", "/user-plans"), ("PUT", "/users/{id}/plan"),
            ("PUT", "/users/current/status"), ("DELETE", "/users/{id}"),
        })
        {
            var endpoint = Assert.Single(endpoints, e => e.RoutePattern.RawText?.TrimEnd('/') == path &&
                e.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains(method));
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), item => item.Policy == "Administrator");
        }
    }
}
