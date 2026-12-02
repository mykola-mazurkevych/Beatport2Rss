using System.Security.Claims;
using Beatport2Rss.Api;
using Beatport2Rss.Api.Endpoints.Users;
using Beatport2Rss.Api.Infrastructure;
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
    [InlineData(true, "true", true)]
    [InlineData(false, "true", false)]
    public async Task AdministratorPolicy_RequiresAuthenticatedAdminClaim(bool authenticated, string? claim, bool allowed)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAdministratorAuthorization();
        await using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var claims = claim is null ? Array.Empty<Claim>() : [new Claim("administrator", claim)];
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "test" : null));

        var result = await authorization.AuthorizeAsync(principal, null, "Administrator");

        Assert.Equal(allowed, result.Succeeded);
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
