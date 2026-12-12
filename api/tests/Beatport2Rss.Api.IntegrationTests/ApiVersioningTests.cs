using System.Net;
using System.Net.Mime;
using System.Text.Json;

using Beatport2Rss.Api.Application.Dtos.EmailConfirmations;
using Beatport2Rss.Api.Application.Dtos.Feeds;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Queries;
using Beatport2Rss.Api.Application.UseCases.Feeds.Queries;
using Beatport2Rss.Api.Endpoints.EmailConfirmations;
using Beatport2Rss.Api.Endpoints.Rss;
using Beatport2Rss.Api.Middlewares;

using FluentResults;

using Mediator;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.IntegrationTests;

public sealed class ApiVersioningTests
{
    [Theory]
    [InlineData(null, HttpStatusCode.OK, null)]
    [InlineData("1.0", HttpStatusCode.OK, null)]
    [InlineData("2.0", HttpStatusCode.BadRequest, "UnsupportedApiVersion")]
    [InlineData("invalid", HttpStatusCode.BadRequest, "InvalidApiVersion")]
    public async Task VersionedEndpoint_UsesRequestedVersion(
        string? version,
        HttpStatusCode expectedStatus,
        string? expectedError)
    {
        await using var app = await StartAppAsync();
        using var client = CreateClient(app);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/email-confirmations/12345678-1234-4234-8234-123456789abc");
        if (version is not null)
        {
            request.Headers.Add("Api-Version", version);
        }

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Contains("Accept-Encoding", response.Headers.Vary);
        Assert.Contains("Api-Version", response.Headers.Vary);
        Assert.Equal("1", Assert.Single(response.Headers.GetValues("api-supported-versions")));
        if (expectedError is not null)
        {
            Assert.Equal(MediaTypeNames.Application.ProblemJson, response.Content.Headers.ContentType?.MediaType);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            Assert.Equal(expectedError, body.RootElement.GetProperty("code").GetString());
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1.0")]
    [InlineData("2.0")]
    [InlineData("invalid")]
    public async Task RssEndpoint_IgnoresApiVersion(string? version)
    {
        await using var app = await StartAppAsync();
        using var client = CreateClient(app);
        using var request = new HttpRequestMessage(HttpMethod.Get, "/feeds/example/rss");
        if (version is not null)
        {
            request.Headers.Add("Api-Version", version);
        }

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/rss+xml", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        Assert.Equal("<rss />", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.DoesNotContain("Api-Version", response.Headers.Vary);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("api-version")]
    public async Task VersionedEndpoint_PreservesExistingVary(string existingVary)
    {
        await using var app = await StartAppAsync(existingVary);
        using var client = CreateClient(app);

        using var response = await client.GetAsync(
            new Uri("/email-confirmations/12345678-1234-4234-8234-123456789abc", UriKind.Relative),
            TestContext.Current.CancellationToken);

        Assert.Equal(existingVary, Assert.Single(response.Headers.Vary));
    }

    [Theory]
    [InlineData("1.0", HttpStatusCode.MethodNotAllowed)]
    [InlineData("2.0", HttpStatusCode.BadRequest)]
    public async Task VersionedEndpoint_MethodNotAllowed_VariesByVersion(string version, HttpStatusCode expectedStatus)
    {
        await using var app = await StartAppAsync();
        using var client = CreateClient(app);
        using var request = new HttpRequestMessage(HttpMethod.Delete, "/email-confirmations/12345678-1234-4234-8234-123456789abc");
        request.Headers.Add("Api-Version", version);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Contains("Api-Version", response.Headers.Vary);
    }

    private static async Task<WebApplication> StartAppAsync(string existingVary = "Accept-Encoding")
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddProblemDetails();
        builder.Services.AddAuthorization();
        builder.Services.AddApiVersioning(ApiVersioningConfiguration.Configure);

        var mediator = new Mock<IMediator>(MockBehavior.Strict);
        mediator.Setup(value => value.Send(It.IsAny<GetEmailConfirmationQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((GetEmailConfirmationQuery query, CancellationToken _) =>
                Result.Ok(new EmailConfirmationDto(query.Id, false, false)));
        mediator.Setup(value => value.Send(It.IsAny<GetRssFeedQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Ok(new RssFeedDocumentDto { Content = "<rss />" }));
        builder.Services.AddSingleton(mediator.Object);

        var app = builder.Build();
        app.UseApiVersionVaryMiddleware();
        app.Use((context, next) =>
        {
            context.Response.Headers.AppendCommaSeparatedValues(HeaderNames.Vary, existingVary);
            return next(context);
        });
        app.UseAuthorization();

        var versionSet = app.NewApiVersionSet().HasApiVersion(ApiVersionsContainer.V1).ReportApiVersions().Build();
        app.BuildEmailConfirmationEndpoints(versionSet);
        app.BuildRssFeedEndpoints();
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
