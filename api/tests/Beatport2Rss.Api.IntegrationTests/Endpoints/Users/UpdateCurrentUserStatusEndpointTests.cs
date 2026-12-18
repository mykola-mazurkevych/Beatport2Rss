using System.Security.Claims;

using Asp.Versioning;

using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Endpoints.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.IntegrationTests.Endpoints.Users;

public sealed class UpdateCurrentUserStatusEndpointTests
{
    [Theory]
    [InlineData("""{"isActive":true,"emailAddress":"USER@example.test"}""", StatusCodes.Status204NoContent)]
    [InlineData("""{"isActive":true}""", StatusCodes.Status400BadRequest)]
    [InlineData("""{"isActive":true,"emailAddress":null}""", StatusCodes.Status400BadRequest)]
    [InlineData("""{"isActive":true,"emailAddress":"invalid"}""", StatusCodes.Status400BadRequest)]
    public async Task Put_RequiresEmailAndUsesAuthenticatedUser(string body, int expectedStatusCode)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var userId = UserId.Create(Guid.NewGuid());
        var user = User.Create(
            userId,
            DateTimeOffset.UtcNow,
            EmailAddress.Create("user@example.test"),
            PasswordHash.Create("hash"),
            null,
            null,
            UserStatus.Pending,
            null,
            UserPlanIds.Demo);
        var repository = new Mock<IUserCommandRepository>(MockBehavior.Strict);
        var unitOfWork = new Mock<IUnitOfWork>(MockBehavior.Strict);
        var succeeds = expectedStatusCode == StatusCodes.Status204NoContent;
        if (succeeds)
        {
            repository.Setup(value => value.FindAsync(userId, cancellationToken)).ReturnsAsync(user);
            unitOfWork.Setup(value => value.SaveChangesAsync(cancellationToken)).Returns(Task.CompletedTask);
        }

        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthorization();
        builder.Services.AddApiVersioning();
        builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PersistentSessionOptions:IdleTimeoutInDays"] = "30",
            ["PersistentSessionOptions:AbsoluteLifetimeInDays"] = "90",
            ["EmailConfirmationOptions:IsEnabled"] = "false",
            ["EmailConfirmationOptions:LifetimeInHours"] = "24",
            ["EmailConfirmationOptions:From"] = "no-reply@example.test",
            ["EmailConfirmationOptions:Uri"] = "https://example.test/confirm-email",
        });
        builder.Services.AddApplication(builder.Configuration);
        builder.Services.AddSingleton(repository.Object);
        builder.Services.AddSingleton(Mock.Of<ISessionCommandRepository>());
        builder.Services.AddSingleton(Mock.Of<IDatabaseTransaction>());
        builder.Services.AddSingleton(unitOfWork.Object);
        await using var app = builder.Build();
        var versionSet = app.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).Build();
        app.BuildUserEndpoints(versionSet);
        var endpoint = Assert.Single(
            ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>(),
            value => value.RoutePattern.RawText == "/users/current/status");
        var context = new DefaultHttpContext
        {
            RequestServices = app.Services,
            RequestAborted = cancellationToken,
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId.ToString())], "test")),
        };
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new BodyDetectionFeature());
        context.Request.Method = HttpMethods.Put;
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(body));
        context.Response.Body = new MemoryStream();

        await endpoint.RequestDelegate!(context);

        Assert.Equal(expectedStatusCode, context.Response.StatusCode);
        Assert.Equal(succeeds ? UserStatus.Active : UserStatus.Pending, user.Status);
        repository.Verify(value => value.FindAsync(userId, cancellationToken), succeeds ? Times.Once() : Times.Never());
        repository.VerifyNoOtherCalls();
        unitOfWork.Verify(value => value.SaveChangesAsync(cancellationToken), succeeds ? Times.Once() : Times.Never());
        unitOfWork.VerifyNoOtherCalls();
    }

    private sealed class BodyDetectionFeature : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }
}
