using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.UseCases.Sessions.Queries;
using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Api.Application.UseCases.UserPlans.Queries;
using Beatport2Rss.Api.Application.Dtos.UserPlans;
using Beatport2Rss.Api.Application.Querying.Paging;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Endpoints.EmailConfirmations;
using Beatport2Rss.Api.Endpoints.Feeds;
using Beatport2Rss.Api.Endpoints.Feeds.Requests;
using Beatport2Rss.Api.Endpoints.Rss;
using Beatport2Rss.Api.Endpoints.Sessions;
using Beatport2Rss.Api.Endpoints.Subscriptions;
using Beatport2Rss.Api.Endpoints.Subscriptions.Requests;
using Beatport2Rss.Api.Endpoints.Tags;
using Beatport2Rss.Api.Endpoints.Users;
using Beatport2Rss.Api.Endpoints.UserPlans;
using Beatport2Rss.Api.Infrastructure.Extensions;
using Beatport2Rss.Api.Infrastructure;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;

using FluentResults;

using Mediator;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Moq;

using Xunit;

using AdminListUserPlansQuery = Beatport2Rss.Api.Application.UseCases.Users.Queries.ListUserPlansQuery;
using AdminUserPlanReadModel = Beatport2Rss.Api.Application.ReadModels.Users.UserPlanReadModel;

namespace Beatport2Rss.Api.IntegrationTests;

public sealed class OpenApiContractTests
{
    private static readonly string[] s_subscriptionTypeNames = ["Artist", "Label"];

    [Fact]
    public async Task UserPlans_AreAvailableAnonymously()
    {
        await using var app = await StartAppAsync(authenticated: false);
        using var client = CreateClient(app);
        using var response = await client.GetAsync(new Uri("/user-plans?size=2&next=cursor", UriKind.Relative), TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        Mock.Get(app.Services.GetRequiredService<IMediator>()).Verify(value => value.Send(
            It.Is<ListUserPlansQuery>(query => query.Pagination.Size == 2 && query.Pagination.Next == "cursor"),
            It.IsAny<CancellationToken>()), Times.Once);
        Assert.Equal("10", response.Headers.GetValues("X-Page-Size").Single());
        Assert.Equal("1", response.Headers.GetValues("X-Page-Total-Items-Count").Single());
        Assert.False(response.Headers.Contains("X-Page-Next"));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var plan = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal("Demo", plan.GetProperty("name").GetString());
        Assert.Equal(1, plan.GetProperty("maxFeedsPerUser").GetInt32());
        Assert.False(plan.TryGetProperty("isHidden", out _));
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Forbidden)]
    [InlineData(true, HttpStatusCode.OK)]
    public async Task AdminUserPlans_RequireAdministratorAndIncludeHiddenPlans(bool administrator, HttpStatusCode expected)
    {
        await using var app = await StartAppAsync(administrator: administrator);
        using var client = CreateClient(app);
        using var response = await client.GetAsync(new Uri("/admin/user-plans", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Equal(expected, response.StatusCode);
        if (administrator)
        {
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            Assert.True(Assert.Single(document.RootElement.EnumerateArray()).GetProperty("isHidden").GetBoolean());
        }
        Mock.Get(app.Services.GetRequiredService<IMediator>()).Verify(
            mediator => mediator.Send(It.IsAny<AdminListUserPlansQuery>(), It.IsAny<CancellationToken>()),
            administrator ? Times.Once : Times.Never);
    }

    [Fact]
    public async Task CurrentSession_ProductionJsonUsesScalarValueObjects()
    {
        await using var app = await StartAppAsync();
        var options = app.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
        var id = Guid.NewGuid();
        var session = new GetSessionResponse(SessionId.Create(id), DateTimeOffset.UtcNow,
            EmailAddress.Create("user@example.test"), null, null, null, null, false);

        var json = JsonSerializer.SerializeToElement(session, options);

        Assert.Equal(id.ToString(), json.GetProperty("sessionId").GetString());
        Assert.Equal("user@example.test", json.GetProperty("emailAddress").GetString());
    }

    [Fact]
    public async Task Requests_ProductionJsonReadsScalarValueObjects()
    {
        await using var app = await StartAppAsync();
        var options = app.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;

        var feedSubscription = JsonSerializer.Deserialize<CreateFeedSubscriptionRequest>("""{"subscriptionSlug":"example"}""", options);
        var subscription = JsonSerializer.Deserialize<RequestSubscriptionRequest>("""{"type":"Artist","beatportId":123}""", options);

        Assert.NotNull(feedSubscription);
        Assert.NotNull(subscription);
        Assert.Equal("example", feedSubscription.SubscriptionSlug.Value);
        Assert.Equal(123, subscription.BeatportId.Value);
    }

    [Theory]
    [InlineData("\"Artist\"", SubscriptionType.Artist)]
    [InlineData("\"artist\"", SubscriptionType.Artist)]
    [InlineData("\"ARTIST\"", SubscriptionType.Artist)]
    [InlineData("\"Label\"", SubscriptionType.Label)]
    public async Task Requests_ProductionJsonReadsEnumNamesIgnoringCase(string json, SubscriptionType expected)
    {
        await using var app = await StartAppAsync();
        var options = app.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;

        Assert.Equal(expected, JsonSerializer.Deserialize<SubscriptionType>(json, options));
        Assert.Equal($"\"{expected}\"", JsonSerializer.Serialize(expected, options));
        Assert.Equal(FeedStatus.Active, JsonSerializer.Deserialize<FeedStatus>("\"Active\"", options));
        Assert.Equal(FeedStatus.Active, JsonSerializer.Deserialize<FeedStatus>("\"active\"", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<UserStatus>("1", options));
    }

    [Fact]
    public void InternalJsonOptions_KeepExistingEnumBehavior()
    {
        var options = new JsonSerializerOptions();
        options.Configure();

        Assert.Equal(SubscriptionType.Artist, JsonSerializer.Deserialize<SubscriptionType>("\"artist\"", options));
        Assert.Equal(SubscriptionType.Label, JsonSerializer.Deserialize<SubscriptionType>("1", options));
    }

    [Theory]
    [InlineData("\"Artist\"", SubscriptionType.Artist)]
    [InlineData("\"Label\"", SubscriptionType.Label)]
    [InlineData("\"artist\"", SubscriptionType.Artist)]
    [InlineData("\"ARTIST\"", SubscriptionType.Artist)]
    public async Task SubscriptionRequest_EnumName_IsBoundIgnoringCase(string value, SubscriptionType expected)
    {
        await using var app = await StartAppAsync();
        using var client = CreateClient(app);
        using var content = new StringContent($$"""{"type":{{value}},"beatportId":123}""", Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(
            new Uri("/subscriptions", UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Mock.Get(app.Services.GetRequiredService<IMediator>()).Verify(
            mediator => mediator.Send(
                It.Is<RequestSubscriptionCommand>(command => command.Type == expected && command.BeatportId.Value == 123),
                It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("\"0\"")]
    [InlineData("\"Unknown\"")]
    [InlineData("null")]
    public async Task SubscriptionRequest_InvalidEnumValue_ReturnsBadRequest(string value)
    {
        await using var app = await StartAppAsync();
        using var client = CreateClient(app);
        using var content = new StringContent($$"""{"type":{{value}},"beatportId":123}""", Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(
            new Uri("/subscriptions", UriKind.Relative), content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("application/json", "{", HttpStatusCode.BadRequest)]
    [InlineData("text/plain", "{}", HttpStatusCode.UnsupportedMediaType)]
    public async Task ConfirmEmail_InvalidRequest_ReturnsFrameworkError(string contentType, string body, HttpStatusCode status)
    {
        await using var app = await StartAppAsync();
        using var client = CreateClient(app);
        using var content = new StringContent(body, Encoding.UTF8, contentType);
        using var response = await client.PutAsync(
            new Uri("/email-confirmations/12345678-1234-4234-8234-123456789abc", UriKind.Relative),
            content,
            TestContext.Current.CancellationToken);

        Assert.Equal(status, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task OpenApi_AdminEndpoints_DescribeErrorsAndPagination()
    {
        await using var app = await StartAppAsync();
        using var client = CreateClient(app);
        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var paths = document.RootElement.GetProperty("paths");

        foreach (var (path, method, statuses) in new[]
        {
            ("/users", "get", new[] { "400", "401", "403", "500" }),
            ("/users/{id}/plan", "put", new[] { "400", "401", "403", "404", "500" }),
            ("/admin/user-plans", "get", new[] { "400", "401", "403", "500" })
        })
        {
            var operation = paths.GetProperty(path).GetProperty(method);
            Assert.Contains(operation.GetProperty("security").EnumerateArray(), requirement => requirement.TryGetProperty("Bearer", out _));
            var responses = operation.GetProperty("responses");
            foreach (var status in statuses)
            {
                var content = responses.GetProperty(status).GetProperty("content");
                Assert.True(content.TryGetProperty("application/problem+json", out _), $"{method} {path}: {status}");
                Assert.False(content.TryGetProperty("application/json", out _), $"{method} {path}: {status}");
            }

            foreach (var status in new[] { "401", "403" })
            {
                Assert.Contains("empty", responses.GetProperty(status).GetProperty("description").GetString(), StringComparison.Ordinal);
            }

            var validationSchema = responses.GetProperty("400").GetProperty("content")
                .GetProperty("application/problem+json").GetProperty("schema").GetProperty("allOf");
            Assert.True(validationSchema[1].GetProperty("properties").TryGetProperty("errors", out _));
        }

        var planUpdateResponses = paths.GetProperty("/users/{id}/plan").GetProperty("put").GetProperty("responses");
        Assert.False(planUpdateResponses.GetProperty("204").TryGetProperty("content", out _));
        Assert.True(planUpdateResponses.TryGetProperty("415", out _));

        var headers = paths.GetProperty("/users").GetProperty("get").GetProperty("responses")
            .GetProperty("200").GetProperty("headers");
        foreach (var name in new[] { "X-Page-Size", "X-Page-Total-Count", "X-Page-Items-Count", "X-Page-Total-Items-Count", "X-Page-Next", "X-Page-Previous" })
        {
            Assert.True(headers.TryGetProperty(name, out _), $"Users list is missing {name}");
        }
    }

    [Fact]
    public async Task OpenApi_DescribesAuthorizationResponsesAndRssHeaders()
    {
        await using var app = await StartAppAsync();
        using var client = CreateClient(app);
        using var response = await client.GetAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var paths = document.RootElement.GetProperty("paths");
        Assert.Contains("case-insensitive", paths.GetProperty("/subscriptions").GetProperty("post")
            .GetProperty("description").GetString(), StringComparison.Ordinal);
        var feedParameters = paths.GetProperty("/feeds").GetProperty("get").GetProperty("parameters");
        Assert.Contains(feedParameters.EnumerateArray(),
            parameter => parameter.GetProperty("name").GetString() == "Api-Version" &&
                         parameter.GetProperty("in").GetString() == "header");

        foreach (var (path, method) in new[]
        {
            ("/users", "post"),
            ("/sessions", "post"),
            ("/email-confirmations/{id}", "get"),
            ("/email-confirmations/{id}", "put"),
            ("/user-plans", "get"),
            ("/feeds/{slug}/rss", "get")
        })
        {
            var operation = paths.GetProperty(path).GetProperty(method);
            Assert.False(operation.TryGetProperty("security", out var security) && security.GetArrayLength() > 0);
        }

        foreach (var (path, method) in new[]
        {
            ("/feeds", "post"),
            ("/email-confirmations", "post"),
            ("/users/current", "get")
        })
        {
            var security = paths.GetProperty(path).GetProperty(method).GetProperty("security");
            Assert.Contains(security.EnumerateArray(), requirement => requirement.TryGetProperty("Bearer", out _));
        }

        foreach (var (path, method) in new[]
        {
            ("/feeds", "get"),
            ("/tags", "get"),
            ("/subscriptions", "get"),
            ("/subscriptions/{slug}", "get"),
            ("/email-confirmations/{id}", "get")
        })
        {
            var responses = paths.GetProperty(path).GetProperty(method).GetProperty("responses");
            Assert.True(responses.GetProperty("400").GetProperty("content").TryGetProperty("application/problem+json", out _));
        }

        foreach (var method in new[] { "post", "delete" })
        {
            var responses = paths.GetProperty("/subscriptions/{slug}/tags").GetProperty(method).GetProperty("responses");
            Assert.True(responses.TryGetProperty("403", out _));
        }

        var createFeed = paths.GetProperty("/feeds").GetProperty("post").GetProperty("responses");
        Assert.False(createFeed.GetProperty("201").TryGetProperty("content", out _));
        Assert.True(createFeed.GetProperty("409").GetProperty("content").TryGetProperty("application/problem+json", out _));
        var validationSchema = createFeed.GetProperty("400").GetProperty("content")
            .GetProperty("application/problem+json").GetProperty("schema").GetProperty("allOf");
        var errors = validationSchema[1].GetProperty("properties").GetProperty("errors");
        Assert.Equal("object", errors.GetProperty("type").GetString());
        Assert.Equal("array", errors.GetProperty("additionalProperties").GetProperty("type").GetString());
        Assert.Equal("string", errors.GetProperty("additionalProperties").GetProperty("items").GetProperty("type").GetString());
        Assert.Equal("string", validationSchema[1].GetProperty("properties").GetProperty("code").GetProperty("type").GetString());
        Assert.False(validationSchema[1].TryGetProperty("required", out _));

        var updateFeed = paths.GetProperty("/feeds/{slug}").GetProperty("put").GetProperty("responses");
        Assert.True(updateFeed.TryGetProperty("302", out _));
        Assert.False(updateFeed.TryGetProperty("204", out _));

        var updateTag = paths.GetProperty("/tags/{slug}/name").GetProperty("put").GetProperty("responses");
        Assert.True(updateTag.TryGetProperty("302", out _));
        Assert.True(updateTag.TryGetProperty("409", out _));
        Assert.False(updateTag.TryGetProperty("200", out _));

        var confirmEmail = paths.GetProperty("/email-confirmations/{id}").GetProperty("put").GetProperty("responses");
        foreach (var statusCode in new[] { "404", "409", "422" })
        {
            Assert.True(confirmEmail.TryGetProperty(statusCode, out _));
        }

        var updateStatus = paths.GetProperty("/users/current/status").GetProperty("put").GetProperty("responses");
        Assert.True(updateStatus.TryGetProperty("404", out _));
        Assert.True(updateStatus.TryGetProperty("422", out _));

        var currentSessionSchema = paths.GetProperty("/sessions/current").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.EndsWith("/GetSessionResponse", currentSessionSchema.GetProperty("$ref").GetString(), StringComparison.Ordinal);
        var schemas = document.RootElement.GetProperty("components").GetProperty("schemas");
        var sessionIdSchema = schemas.GetProperty("SessionId");
        Assert.True(sessionIdSchema.TryGetProperty("type", out var sessionIdType), sessionIdSchema.ToString());
        Assert.Equal("string", sessionIdType.GetString());
        Assert.Equal("uuid", sessionIdSchema.GetProperty("format").GetString());
        var emailSchema = schemas.GetProperty("EmailAddress");
        Assert.True(emailSchema.TryGetProperty("type", out var emailType), emailSchema.ToString());
        Assert.Equal("string", emailType.GetString());
        Assert.Equal("string", schemas.GetProperty("Slug").GetProperty("type").GetString());
        Assert.Equal("integer", schemas.GetProperty("BeatportId").GetProperty("type").GetString());
        Assert.Equal("int32", schemas.GetProperty("BeatportId").GetProperty("format").GetString());
        var subscriptionType = schemas.GetProperty("SubscriptionType");
        Assert.Equal(s_subscriptionTypeNames, subscriptionType.GetProperty("enum").EnumerateArray().Select(value => value.GetString()));
        var accessTokenType = schemas.GetProperty("AccessTokenType");
        Assert.Equal(Enum.GetNames<AccessTokenType>(), accessTokenType.GetProperty("enum").EnumerateArray().Select(value => value.GetString()));

        var rss = paths.GetProperty("/feeds/{slug}/rss").GetProperty("get");
        Assert.True(rss.GetProperty("responses").GetProperty("200").GetProperty("content")
            .TryGetProperty("application/rss+xml", out _));
        Assert.False(rss.GetProperty("responses").GetProperty("304").TryGetProperty("content", out _));
        Assert.Contains(rss.GetProperty("parameters").EnumerateArray(),
            parameter => parameter.GetProperty("name").GetString() == "If-Modified-Since" &&
                         parameter.GetProperty("in").GetString() == "header");
        foreach (var statusCode in new[] { "200", "304" })
        {
            Assert.True(rss.GetProperty("responses").GetProperty(statusCode).GetProperty("headers")
                .TryGetProperty("Last-Modified", out _));
        }

        foreach (var path in new[] { "/feeds", "/tags", "/subscriptions", "/user-plans" })
        {
            var headers = paths.GetProperty(path).GetProperty("get").GetProperty("responses")
                .GetProperty("200").GetProperty("headers");
            foreach (var name in new[] { "X-Page-Size", "X-Page-Total-Count", "X-Page-Items-Count", "X-Page-Total-Items-Count", "X-Page-Next", "X-Page-Previous" })
            {
                Assert.True(headers.TryGetProperty(name, out _), $"{path} is missing {name}");
            }
        }

        foreach (var (path, method, status) in new[]
        {
            ("/feeds", "post", "201"),
            ("/tags", "post", "201"),
            ("/sessions", "post", "201"),
            ("/feeds/{slug}", "put", "302"),
            ("/tags/{slug}/name", "put", "302")
        })
        {
            Assert.True(paths.GetProperty(path).GetProperty(method).GetProperty("responses")
                .GetProperty(status).GetProperty("headers").TryGetProperty("Location", out _));
        }

        Assert.True(paths.GetProperty("/users/{id}").GetProperty("delete").GetProperty("responses").TryGetProperty("403", out _));
        var confirmResponses = paths.GetProperty("/email-confirmations/{id}").GetProperty("put").GetProperty("responses");
        Assert.Contains("empty", confirmResponses.GetProperty("400").GetProperty("description").GetString(), StringComparison.Ordinal);
        Assert.True(confirmResponses.TryGetProperty("415", out _));
        var protectedResponses = paths.GetProperty("/feeds").GetProperty("post").GetProperty("responses");
        foreach (var status in new[] { "401", "403" })
        {
            Assert.Contains("empty", protectedResponses.GetProperty(status).GetProperty("description").GetString(), StringComparison.Ordinal);
        }
    }

    private static async Task<WebApplication> StartAppAsync(bool authenticated = true, bool administrator = false)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Configure());
        builder.Services.ConfigureHttpJsonOptions(JsonOptionsConfiguration.Configure);
        builder.Services.AddAdministratorAuthorization();
        builder.Services.AddAuthentication();
        var id = UserId.Create(Guid.NewGuid());
        var user = User.Create(id, DateTimeOffset.UtcNow, EmailAddress.Create("admin@example.test"),
            PasswordHash.Create("hash"), null, null, UserStatus.Active, null, UserPlanIds.Demo);
        var users = new Mock<IUserCommandRepository>();
        users.Setup(value => value.FindAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
        builder.Services.AddSingleton(users.Object);
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, id.ToString()) };
        if (administrator)
        {
            claims.Add(new Claim("administrator", "true"));
        }
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "Bearer"));
        var authentication = new Mock<IAuthenticationService>();
        authentication.Setup(value => value.ForbidAsync(It.IsAny<HttpContext>(), It.IsAny<string?>(), It.IsAny<AuthenticationProperties?>()))
            .Callback<HttpContext, string?, AuthenticationProperties?>((context, _, _) => context.Response.StatusCode = StatusCodes.Status403Forbidden)
            .Returns(Task.CompletedTask);
        builder.Services.AddSingleton(authentication.Object);
        var schemes = new Mock<IAuthenticationSchemeProvider>();
        schemes.Setup(value => value.GetAllSchemesAsync()).ReturnsAsync(
            [new AuthenticationScheme("Bearer", null, typeof(IAuthenticationHandler))]);
        builder.Services.AddSingleton(schemes.Object);
        var mediator = new Mock<IMediator>();
        mediator.Setup(value => value.Send(It.IsAny<RequestSubscriptionCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        mediator.Setup(value => value.Send(It.IsAny<ListUserPlansQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new Page<UserPlanPaginableDto>(
                [new UserPlanPaginableDto(UserPlanIds.Demo, UserPlanName.Create("Demo"), 1, 10)],
                new PageInfo(10, 1, 1, null, null))));
        mediator.Setup(value => value.Send(It.IsAny<AdminListUserPlansQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok<IReadOnlyList<AdminUserPlanReadModel>>(
                [new(UserPlanIds.HiddenUnlimited, "Hidden", null, null, true)]));
        builder.Services.AddSingleton(mediator.Object);
        builder.Services.AddApiVersioning(ApiVersioningConfiguration.Configure)
            .AddApiExplorer(options =>
            {
                options.GroupNameFormat = "'v'VVV";
                options.SubstituteApiVersionInUrl = false;
            })
            .AddOpenApi(OpenApiConfiguration.Configure);

        var app = builder.Build();
        app.UseAuthentication();
        app.Use((context, next) =>
        {
            if (authenticated)
            {
                context.User = principal;
            }
            return next(context);
        });
        app.UseAuthorization();
        app.MapOpenApi().WithDocumentPerVersion();
        var versionSet = app.NewApiVersionSet().HasApiVersion(ApiVersionsContainer.V1).ReportApiVersions().Build();
        app.BuildEmailConfirmationEndpoints(versionSet)
            .BuildFeedEndpoints(versionSet)
            .BuildRssFeedEndpoints()
            .BuildSessionEndpoints(versionSet)
            .BuildSubscriptionEndpoints(versionSet)
            .BuildTagEndpoints(versionSet)
            .BuildAdminUserPlanEndpoints(versionSet)
            .BuildUserEndpoints(versionSet)
            .BuildUserPlanEndpoints(versionSet);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static HttpClient CreateClient(WebApplication app)
    {
        var server = app.Services.GetRequiredService<IServer>();
        var addresses = server.Features.Get<IServerAddressesFeature>()!;
        return new HttpClient { BaseAddress = new Uri(Assert.Single(addresses.Addresses)) };
    }
}
