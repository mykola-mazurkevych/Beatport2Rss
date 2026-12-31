using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

using Beatport2Rss.Api.Application.Dtos.Feeds;
using Beatport2Rss.Api.Application.Dtos.Subscriptions;
using Beatport2Rss.Api.Application.Dtos.UserPlans;
using Beatport2Rss.Api.Application.UseCases.Feeds.Queries;
using Beatport2Rss.Api.Application.UseCases.Sessions.Queries;
using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;
using Beatport2Rss.Api.Application.UseCases.UserPlans.Queries;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Endpoints.EmailConfirmations;
using Beatport2Rss.Api.Endpoints.Feeds;
using Beatport2Rss.Api.Endpoints.Feeds.Requests;
using Beatport2Rss.Api.Endpoints.Rss;
using Beatport2Rss.Api.Endpoints.Sessions;
using Beatport2Rss.Api.Endpoints.Subscriptions;
using Beatport2Rss.Api.Endpoints.Subscriptions.Requests;
using Beatport2Rss.Api.Endpoints.Subscriptions.Responses;
using Beatport2Rss.Api.Endpoints.Tags;
using Beatport2Rss.Api.Endpoints.UserPlans;
using Beatport2Rss.Api.Endpoints.Users;
using Beatport2Rss.Api.Infrastructure.Extensions;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Feeds;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Pagination.Models;

using FluentResults;
using Mediator;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace Beatport2Rss.Api.IntegrationTests;

public sealed class OpenApiContractTests
{
    [Fact]
    public async Task FeedSubscriptions_RequiresAuthentication()
    {
        await using var app = await StartAppAsync(authenticated: false);
        using var client = CreateClient(app);
        using var response = await client.GetAsync(
            new Uri("/feeds/my-feed/subscriptions", UriKind.Relative),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Mock.Get(app.Services.GetRequiredService<IMediator>()).Verify(
            value => value.Send(It.IsAny<ListFeedSubscriptionsQuery>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task FeedSubscriptions_ReturnsAnEmptyArrayWithCursorPaginationHeaders()
    {
        await using var app = await StartAppAsync();
        using var client = CreateClient(app);
        using var response = await client.GetAsync(
            new Uri("/feeds/my-feed/subscriptions?size=2", UriKind.Relative),
            TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
        Mock.Get(app.Services.GetRequiredService<IMediator>()).Verify(
            value => value.Send(
                It.Is<ListFeedSubscriptionsQuery>(query =>
                    query.FeedSlug.Value == "my-feed" && query.Pagination.Size == 2),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Equal("2", response.Headers.GetValues("X-Page-Size").Single());
        Assert.Equal("0", response.Headers.GetValues("X-Page-Total-Items-Count").Single());
        Assert.False(response.Headers.Contains("X-Page-Next"));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, document.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task UserPlans_AreAvailableAnonymously()
    {
        await using var app = await StartAppAsync(authenticated: false);
        using var client = CreateClient(app);
        using var response = await client.GetAsync(new Uri("/user-plans?size=2&next=cursor", UriKind.Relative), TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        Mock.Get(app.Services.GetRequiredService<IMediator>()).Verify(
            value => value.Send(
                It.Is<ListUserPlansQuery>(query => query.Pagination.Size == 2 && query.Pagination.Next == "cursor"),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Equal("10", response.Headers.GetValues("X-Page-Size").Single());
        Assert.Equal("1", response.Headers.GetValues("X-Page-Total-Items-Count").Single());
        Assert.False(response.Headers.Contains("X-Page-Next"));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var plan = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal("Demo", plan.GetProperty("name").GetString());
        Assert.Equal(1, plan.GetProperty("maxFeedsPerUser").GetInt32());
        Assert.False(plan.TryGetProperty("isHidden", out _));
    }

    [Fact]
    public async Task CurrentSession_ProductionJsonUsesScalarValueObjects()
    {
        await using var app = await StartAppAsync();
        var options = app.Services.GetRequiredService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
        var id = Guid.NewGuid();
        var session = new GetSessionResponse(
            SessionId.Create(id),
            DateTimeOffset.UtcNow,
            EmailAddress.Create("user@example.test"),
            null,
            null,
            null,
            null,
            false);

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

        var hit = new SubscriptionPaginableDto("Beatport artist", SubscriptionType.Artist, BeatportId.Create(123));
        var json = JsonSerializer.SerializeToElement(SubscriptionPaginableResponse.Create(hit), options);
        Assert.Equal("Beatport artist", json.GetProperty("name").GetString());
        Assert.Equal(subscription, json.Deserialize<RequestSubscriptionRequest>(options));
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
                It.IsAny<CancellationToken>()),
            Times.Once);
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

    [Theory]
    [InlineData("Artist", SubscriptionType.Artist)]
    [InlineData("Label", SubscriptionType.Label)]
    [InlineData("0", SubscriptionType.Artist)]
    [InlineData("1", SubscriptionType.Label)]
    public async Task SubscriptionSearch_ForwardsPageAndReturnsPaginationHeaders(string type, SubscriptionType expected)
    {
        await using var app = await StartAppAsync();
        var mediator = Mock.Get(app.Services.GetRequiredService<IMediator>());
        var dto = new SubscriptionPaginableDto("Beatport result", expected, BeatportId.Create(123));
        mediator.Setup(value => value.Send(It.IsAny<ListSubscriptionsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new OffsetPage<SubscriptionPaginableDto>([dto], new OffsetPageInfo(2, 5, 1, 12))));
        using var client = CreateClient(app);
        var cancellationToken = TestContext.Current.CancellationToken;

        using var response = await client.GetAsync(
            new Uri($"/subscriptions?search=techno&type={type}&pageNumber=2&size=5", UriKind.Relative),
            cancellationToken);

        response.EnsureSuccessStatusCode();
        Assert.Equal("2", Assert.Single(response.Headers.GetValues("X-Page-Number")));
        Assert.Equal("5", Assert.Single(response.Headers.GetValues("X-Page-Size")));
        Assert.Equal("1", Assert.Single(response.Headers.GetValues("X-Page-Items-Count")));
        Assert.Equal("12", Assert.Single(response.Headers.GetValues("X-Page-Total-Items-Count")));
        Assert.False(response.Headers.Contains("X-Page-Next"));
        Assert.False(response.Headers.Contains("X-Page-Previous"));
        Assert.Equal("3", Assert.Single(response.Headers.GetValues("X-Page-Total-Count")));
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        var hit = Assert.Single(payload.RootElement.EnumerateArray());
        Assert.Equal(3, hit.EnumerateObject().Count());
        Assert.Equal("Beatport result", hit.GetProperty("name").GetString());
        Assert.Equal(expected.ToString(), hit.GetProperty("type").GetString());
        Assert.Equal(123, hit.GetProperty("beatportId").GetInt32());
        mediator.Verify(
            value => value.Send(
                It.Is<ListSubscriptionsQuery>(query => query.Search == "techno" && query.Type == expected &&
                    query.Pagination.PageNumber == 2 && query.Pagination.Size == 5),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("&pageNumber=0")]
    public async Task SubscriptionSearch_UsesFirstPageForOmittedOrNonPositivePageNumbers(string pagination)
    {
        await using var app = await StartAppAsync();
        var mediator = Mock.Get(app.Services.GetRequiredService<IMediator>());
        mediator.Setup(value => value.Send(It.IsAny<ListSubscriptionsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new OffsetPage<SubscriptionPaginableDto>([], new OffsetPageInfo(1, 20, 0, 0))));
        using var client = CreateClient(app);
        var cancellationToken = TestContext.Current.CancellationToken;

        using var response = await client.GetAsync(
            new Uri($"/subscriptions?search=techno&type=Artist{pagination}", UriKind.Relative),
            cancellationToken);

        response.EnsureSuccessStatusCode();
        Assert.Equal("1", Assert.Single(response.Headers.GetValues("X-Page-Number")));
        Assert.Equal("20", Assert.Single(response.Headers.GetValues("X-Page-Size")));
        using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        Assert.Empty(payload.RootElement.EnumerateArray());
        mediator.Verify(
            value => value.Send(
                It.Is<ListSubscriptionsQuery>(query => query.Pagination.PageNumber == 1 && query.Pagination.Size == 20),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData("")]
    [InlineData("&type=")]
    [InlineData("&type=unknown")]
    [InlineData("&type=ARTIST")]
    [InlineData("&type=label")]
    [InlineData("&filterRequest=artist")]
    public async Task SubscriptionSearch_RejectsMissingOrUnparseableType(string filter)
    {
        await using var app = await StartAppAsync();
        using var client = CreateClient(app);
        using var response = await client.GetAsync(
            new Uri($"/subscriptions?search=techno{filter}", UriKind.Relative),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Mock.Get(app.Services.GetRequiredService<IMediator>()).Verify(
            value => value.Send(It.IsAny<ListSubscriptionsQuery>(), It.IsAny<CancellationToken>()),
            Times.Never);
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
        Assert.Contains(
            "case-insensitive",
            paths.GetProperty("/subscriptions").GetProperty("post")
                .GetProperty("description").GetString(),
            StringComparison.Ordinal);
        var searchResponse = paths.GetProperty("/subscriptions").GetProperty("get").GetProperty("responses")
            .GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.Equal("array", searchResponse.GetProperty("type").GetString());
        Assert.EndsWith("/SubscriptionPaginableResponse", searchResponse.GetProperty("items").GetProperty("$ref").GetString(), StringComparison.Ordinal);
        var searchParameters = paths.GetProperty("/subscriptions").GetProperty("get").GetProperty("parameters");
        var filter = Assert.Single(searchParameters.EnumerateArray(),
            parameter => string.Equals(parameter.GetProperty("name").GetString(), "type", StringComparison.OrdinalIgnoreCase));
        Assert.True(filter.GetProperty("required").GetBoolean());
        Assert.Equal("query", filter.GetProperty("in").GetString());
        var feedParameters = paths.GetProperty("/feeds").GetProperty("get").GetProperty("parameters");
        Assert.Contains(feedParameters.EnumerateArray(),
            parameter => parameter.GetProperty("name").GetString() == "Api-Version" &&
                         parameter.GetProperty("in").GetString() == "header");
        var feedSubscriptions = paths.GetProperty("/feeds/{slug}/subscriptions").GetProperty("get");
        var feedSubscriptionsResponses = feedSubscriptions.GetProperty("responses");
        var feedSubscriptionsSuccess = feedSubscriptionsResponses.GetProperty("200");
        Assert.True(feedSubscriptionsSuccess.GetProperty("headers").TryGetProperty("X-Page-Next", out _));
        Assert.True(feedSubscriptionsSuccess.GetProperty("headers").TryGetProperty("X-Page-Previous", out _));
        Assert.True(feedSubscriptionsResponses.TryGetProperty("404", out _));
        var feedSubscriptionsSchema = feedSubscriptionsSuccess.GetProperty("content")
            .GetProperty("application/json").GetProperty("schema");
        Assert.Equal("array", feedSubscriptionsSchema.GetProperty("type").GetString());
        Assert.EndsWith("/FeedSubscriptionResponse", feedSubscriptionsSchema.GetProperty("items").GetProperty("$ref").GetString(), StringComparison.Ordinal);

        foreach (var (path, method) in new[]
        {
            ("/users", "post"),
            ("/sessions", "post"),
            ("/email-confirmations/{id}", "get"),
            ("/email-confirmations/{id}", "put"),
            ("/user-plans", "get"),
            ("/feeds/{slug}/rss", "get"),
        })
        {
            var operation = paths.GetProperty(path).GetProperty(method);
            Assert.False(operation.TryGetProperty("security", out var security) && security.GetArrayLength() > 0);
        }

        foreach (var (path, method) in new[]
        {
            ("/feeds", "post"),
            ("/feeds/{slug}/subscriptions", "get"),
            ("/email-confirmations", "post"),
            ("/users/current", "get"),
        })
        {
            var security = paths.GetProperty(path).GetProperty(method).GetProperty("security");
            Assert.Contains(security.EnumerateArray(), requirement => requirement.TryGetProperty("Bearer", out _));
        }

        foreach (var (path, method) in new[]
        {
            ("/feeds", "get"),
            ("/feeds/{slug}/subscriptions", "get"),
            ("/tags", "get"),
            ("/subscriptions", "get"),
            ("/subscriptions/{slug}", "get"),
            ("/email-confirmations/{id}", "get"),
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
        Assert.Equal(["Artist", "Label"], subscriptionType.GetProperty("enum").EnumerateArray().Select(value => value.GetString()));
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

        var subscriptionResponses = paths.GetProperty("/subscriptions").GetProperty("get").GetProperty("responses");
        Assert.True(subscriptionResponses.TryGetProperty("502", out _));
        Assert.Contains("empty", subscriptionResponses.GetProperty("400").GetProperty("description").GetString(), StringComparison.Ordinal);
        foreach (var path in new[] { "/feeds", "/tags", "/subscriptions", "/user-plans" })
        {
            var operation = paths.GetProperty(path).GetProperty("get");
            var query = operation.GetProperty("parameters").EnumerateArray()
                .Where(parameter => parameter.GetProperty("in").GetString() == "query")
                .ToDictionary(
                    parameter => parameter.GetProperty("name").GetString()!,
                    parameter => parameter.GetProperty("schema"),
                    StringComparer.OrdinalIgnoreCase);
            AssertIntegerParameter(query["size"]);

            var headers = operation.GetProperty("responses").GetProperty("200").GetProperty("headers");
            foreach (var name in new[] { "X-Page-Size", "X-Page-Total-Count", "X-Page-Items-Count", "X-Page-Total-Items-Count" })
            {
                Assert.True(headers.TryGetProperty(name, out _), $"{path} is missing {name}");
            }

            if (path == "/subscriptions")
            {
                AssertIntegerParameter(query["pageNumber"]);
                Assert.False(query.ContainsKey("page"));
                Assert.False(query.ContainsKey("next"));
                Assert.False(query.ContainsKey("previous"));
                Assert.Equal("integer", headers.GetProperty("X-Page-Number").GetProperty("schema").GetProperty("type").GetString());
                Assert.False(headers.TryGetProperty("X-Page-Next", out _));
                Assert.False(headers.TryGetProperty("X-Page-Previous", out _));
            }
            else
            {
                Assert.Equal("string", query["next"].GetProperty("type").GetString());
                Assert.Equal("string", query["previous"].GetProperty("type").GetString());
                Assert.False(query.ContainsKey("pageNumber"));
                Assert.True(headers.TryGetProperty("X-Page-Next", out _));
                Assert.True(headers.TryGetProperty("X-Page-Previous", out _));
                Assert.False(headers.TryGetProperty("X-Page-Number", out _));
            }
        }

        foreach (var (path, method, status) in new[]
        {
            ("/feeds", "post", "201"),
            ("/tags", "post", "201"),
            ("/sessions", "post", "201"),
            ("/feeds/{slug}", "put", "302"),
            ("/tags/{slug}/name", "put", "302"),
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

    private static void AssertIntegerParameter(JsonElement schema)
    {
        var type = schema.GetProperty("type");
        if (type.ValueKind == JsonValueKind.Array)
        {
            Assert.Contains(type.EnumerateArray(), item => item.GetString() == "integer");
            return;
        }

        Assert.Equal("integer", type.GetString());
    }

    private static async Task<WebApplication> StartAppAsync(bool authenticated = true)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Configure());
        builder.Services.ConfigureHttpJsonOptions(JsonOptionsConfiguration.Configure);
        builder.Services.AddAuthorization();
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "Bearer");
        var principal = new ClaimsPrincipal(identity);
        var mediator = new Mock<IMediator>();
        mediator.Setup(value => value.Send(It.IsAny<RequestSubscriptionCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok());
        mediator.Setup(value => value.Send(It.IsAny<ListFeedSubscriptionsQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new CursorPage<FeedSubscriptionDto>([], CursorPageInfo.Empty(2))));
        mediator.Setup(value => value.Send(It.IsAny<ListUserPlansQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new CursorPage<UserPlanPaginableDto>(
                [new UserPlanPaginableDto(UserPlanIds.Demo, UserPlanName.Create("Demo"), 1, 10)],
                new CursorPageInfo(10, 1, 1, null, null))));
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
