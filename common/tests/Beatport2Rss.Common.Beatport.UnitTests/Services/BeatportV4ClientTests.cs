using System.Net;
using System.Text;
using System.Text.Json;

using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Beatport2Rss.Common.Beatport.UnitTests.Services;

public sealed class BeatportV4ClientTests
{
    [Fact]
    public async Task GetAsync_DeserializesTrackLengthInMilliseconds()
    {
        const string json = """
            {"id":42,"slug":"track","number":1,"name":"Track","mix_name":"Original Mix",
             "length_ms":234567,"sample_url":"https://example.com/sample",
             "genre":{"id":5,"name":"House","slug":"house","url":"https://api.beatport.com/v4/catalog/genres/5/"},
             "artists":[],"remixers":[]}
            """;
        var tokenProvider = new StubTokenProvider(_ => Task.FromResult(Result.Ok("token")));
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        }));
        await using var provider = CreateProvider(tokenProvider, handler);

        var result = await provider.GetRequiredService<IBeatportClient>()
            .GetAsync<BeatportTrackDto>(42, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(234567, result.Value.LengthMilliseconds);
        Assert.Equal(5, result.Value.Genre.Id);
        Assert.Equal("House", result.Value.Genre.Name);
    }

    [Theory]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("www.dosem.net", "https://www.dosem.net/")]
    [InlineData("dosem.net/music", "https://dosem.net/music")]
    [InlineData("http://www.dosem.net/music", "http://www.dosem.net/music")]
    [InlineData("https://www.dosem.net/music", "https://www.dosem.net/music")]
    [InlineData("Some Text", null)]
    [InlineData("not a valid host", null)]
    [InlineData("https://", null)]
    public async Task GetAsync_DeserializesArtistWebsite(string? website, string? expectedWebsite)
    {
        var json = $$"""
            {"id":42,"slug":"artist","name":"Artist","image":{"uri":"https://example.com/image.jpg"},
             "bio":null,"website":{{JsonSerializer.Serialize(website)}}}
            """;
        var tokenProvider = new StubTokenProvider(_ => Task.FromResult(Result.Ok("token")));
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        }));
        await using var provider = CreateProvider(tokenProvider, handler);

        var result = await provider.GetRequiredService<IBeatportClient>()
            .GetAsync<BeatportArtistDto>(42, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal(expectedWebsite, result.Value.Website?.AbsoluteUri);
    }

    [Fact]
    public async Task GetAsync_WhenTokenProvided_ShouldAuthenticateEachRequest()
    {
        using var cancellationSource = new CancellationTokenSource();
        var cancellationToken = cancellationSource.Token;
        var receivedTokens = new List<CancellationToken>();
        var requestCalls = 0;
        var label = new BeatportLabelDto(42, "label", "Label", new BeatportImageDto(new Uri("https://example.com/image.jpg")));
        var tokenProvider = new StubTokenProvider(token =>
        {
            receivedTokens.Add(token);
            return Task.FromResult(Result.Ok($"token-{receivedTokens.Count}"));
        });
        using var handler = new StubHttpMessageHandler((request, _) =>
        {
            requestCalls++;
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal($"token-{requestCalls}", request.Headers.Authorization?.Parameter);
            Assert.Equal(new Uri("https://example.com/v4/labels/42/"), request.RequestUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(label) });
        });
        await using var provider = CreateProvider(tokenProvider, handler);
        var client = provider.GetRequiredService<IBeatportClient>();

        var firstResult = await client.GetAsync<BeatportLabelDto>(42, cancellationToken);
        var secondResult = await client.GetAsync<BeatportLabelDto>(42, cancellationToken);

        Assert.True(firstResult.IsSuccess);
        Assert.Equal(label, firstResult.Value);
        Assert.True(secondResult.IsSuccess);
        Assert.Equal(label, secondResult.Value);
        Assert.Equal(new[] { cancellationToken, cancellationToken }, receivedTokens);
        Assert.Equal(2, requestCalls);
    }

    [Fact]
    public async Task GetAsync_WhenTokenFails_ShouldPreserveErrorsWithoutSendingRequest()
    {
        var errors = new IError[]
        {
            new TransientError("Token service unavailable"),
            new TransientHttpError("Token service error", HttpStatusCode.ServiceUnavailable),
            new RequestTimeoutError("Token service timed out"),
            new TooManyRequestsError("Token service rate limited"),
            new Error("Token service failed"),
        };
        var tokenProvider = new StubTokenProvider(_ => Task.FromResult(Result.Fail<string>(errors)));
        using var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("No HTTP request should be sent when token acquisition fails."));
        await using var provider = CreateProvider(tokenProvider, handler);
        var client = provider.GetRequiredService<IBeatportClient>();

        var result = await client.GetAsync<BeatportLabelDto>(42, TestContext.Current.CancellationToken);

        Assert.True(result.IsFailed);
        Assert.Equal(errors.Length, result.Errors.Count);
        for (var index = 0; index < errors.Length; index++)
        {
            Assert.Same(errors[index], result.Errors[index]);
        }
    }

    [Fact]
    public async Task GetAsync_WhenTokenAcquisitionCanceled_ShouldPropagateCancellation()
    {
        using var cancellationSource = new CancellationTokenSource();
        await cancellationSource.CancelAsync();
        var cancellationToken = cancellationSource.Token;
        var tokenProvider = new StubTokenProvider(token =>
        {
            Assert.Equal(cancellationToken, token);
            return Task.FromCanceled<Result<string>>(token);
        });
        using var handler = new StubHttpMessageHandler((_, _) =>
            throw new InvalidOperationException("No HTTP request should be sent after cancellation."));
        await using var provider = CreateProvider(tokenProvider, handler);
        var client = provider.GetRequiredService<IBeatportClient>();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetAsync<BeatportLabelDto>(42, cancellationToken));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, typeof(UnauthorizedError))]
    [InlineData(HttpStatusCode.Forbidden, typeof(ForbiddenError))]
    [InlineData(HttpStatusCode.NotFound, typeof(NotFoundError))]
    [InlineData(HttpStatusCode.RequestTimeout, typeof(RequestTimeoutError))]
    [InlineData(HttpStatusCode.TooManyRequests, typeof(TooManyRequestsError))]
    [InlineData(HttpStatusCode.ServiceUnavailable, typeof(TransientHttpError))]
    public async Task GetAsync_WhenHttpRequestFails_ShouldPreserveHttpErrorMapping(HttpStatusCode statusCode, Type errorType)
    {
        var tokenProvider = new StubTokenProvider(_ => Task.FromResult(Result.Ok("token")));
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(statusCode)
        {
            Content = JsonContent.Create(new { Detail = "Request failed" }),
        }));
        await using var provider = CreateProvider(tokenProvider, handler);
        var client = provider.GetRequiredService<IBeatportClient>();

        var result = await client.GetAsync<BeatportLabelDto>(42, TestContext.Current.CancellationToken);

        Assert.True(result.IsFailed);
        var error = Assert.Single(result.Errors);
        Assert.IsType(errorType, error);
        Assert.Contains("Request failed", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SearchAsync_RequestsOneReleasePage()
    {
        var requests = 0;
        using var handler = new StubHttpMessageHandler((request, _) =>
        {
            requests++;
            Assert.Equal(new Uri("https://example.com/v4/releases/?artist_id=42&page=1&per_page=1"), request.RequestUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    Results = new[] { new { Id = 42, Slug = "release", Name = "Release" } },
                    Count = 2,
                    Next = "https://example.com/v4/releases/?artist_id=42&page=2&per_page=1",
                }),
            });
        });
        var tokenProvider = new StubTokenProvider(_ => Task.FromResult(Result.Ok("token")));
        await using var provider = CreateProvider(tokenProvider, handler);

        var result = await provider.GetRequiredService<IBeatportClient>().SearchAsync<BeatportReleaseDto>(
            new Dictionary<string, string?> { ["artist_id"] = "42", ["page"] = "1", ["per_page"] = "1" },
            TestContext.Current.CancellationToken);

        Assert.Equal(new BeatportNamedDto(42, "release", "Release"), Assert.Single(result.Value.Dtos));
        Assert.Equal(2, result.Value.Info.TotalItemsCount);
        Assert.NotNull(result.Value.Info.Next);
        Assert.Equal(1, requests);
    }

    [Theory]
    [InlineData("artists")]
    [InlineData("labels")]
    public async Task SearchAsync_RequestsTheTypedPageAndReadsTheDisplayName(string segment)
    {
        using var handler = new StubHttpMessageHandler((request, _) =>
        {
            var expectedUri = new Uri($"https://example.com/v4/search/?q=A%26B&page=2&per_page=25&type={segment}");
            Assert.Equal(expectedUri, request.RequestUri);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new Dictionary<string, object>
                {
                    [segment] = new[] { new { id = 42, slug = "a-b", name = "A&B" } },
                    ["count"] = 26,
                }),
            });
        });
        var tokenProvider = new StubTokenProvider(_ => Task.FromResult(Result.Ok("token")));
        await using var provider = CreateProvider(tokenProvider, handler);
        var client = provider.GetRequiredService<IBeatportClient>();
        var parameters = new Dictionary<string, string?> { ["q"] = "A&B", ["page"] = "2", ["per_page"] = "25" };
        var cancellationToken = TestContext.Current.CancellationToken;

        var result = segment == "artists"
            ? await client.SearchAsync<BeatportArtistDto>(parameters, cancellationToken)
            : await client.SearchAsync<BeatportLabelDto>(parameters, cancellationToken);

        Assert.Equal(new BeatportNamedDto(42, "a-b", "A&B"), Assert.Single(result.Value.Dtos));
        Assert.Equal(26, result.Value.Info.TotalItemsCount);
        Assert.Null(result.Value.Info.Next);
    }

    [Theory]
    [InlineData("""{"count":1,"artists":[null]}""")]
    [InlineData("""{"count":2,"artists":[{"id":42,"slug":"artist","name":"Artist"}]}""")]
    [InlineData("""{"count":1,"next":"next","artists":[{"id":42,"slug":"artist","name":"Artist"}]}""")]
    [InlineData("""{"count":1,"artists":null}""")]
    [InlineData("""{"artists":[]}""")]
    public async Task SearchAsync_WithInvalidPage_ReturnsFailure(string body)
    {
        using var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        }));
        var tokenProvider = new StubTokenProvider(_ => Task.FromResult(Result.Ok("token")));
        await using var provider = CreateProvider(tokenProvider, handler);

        var result = await provider.GetRequiredService<IBeatportClient>().SearchAsync<BeatportArtistDto>(
            new Dictionary<string, string?> { ["q"] = "techno", ["page"] = "1", ["per_page"] = "1" },
            TestContext.Current.CancellationToken);

        Assert.True(result.IsFailed);
    }

    [Fact]
    public async Task SearchAsync_WithInvalidResponseCharset_ReturnsFailure()
    {
        using var handler = new StubHttpMessageHandler((_, _) =>
        {
            var content = new StringContent("""{"artists":[]}""", Encoding.UTF8, "application/json");
            content.Headers.ContentType!.CharSet = "unsupported-charset";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });
        var tokenProvider = new StubTokenProvider(_ => Task.FromResult(Result.Ok("token")));
        await using var provider = CreateProvider(tokenProvider, handler);

        var result = await provider.GetRequiredService<IBeatportClient>()
            .SearchAsync<BeatportArtistDto>(
                new Dictionary<string, string?> { ["q"] = "techno", ["page"] = "1", ["per_page"] = "25" },
                TestContext.Current.CancellationToken);

        Assert.True(result.IsFailed);
    }

    private static ServiceProvider CreateProvider(IBeatportTokenProvider tokenProvider, HttpMessageHandler handler)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["BeatportOptions:ApiV4BaseUri"] = "https://example.com/v4/",
            ["BeatportOptions:WebBaseUri"] = "https://example.com/",
        }).Build();
        var services = new ServiceCollection();
        services.Configure<JsonSerializerOptions>(options => options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase);
        services.AddSingleton(tokenProvider);
        services.AddBeatportClient(configuration);
        services.AddHttpClient(nameof(IBeatportClient)).ConfigurePrimaryHttpMessageHandler(() => handler);
        return services.BuildServiceProvider();
    }

    private sealed class StubTokenProvider(Func<CancellationToken, Task<Result<string>>> provide) : IBeatportTokenProvider
    {
        public Task<Result<string>> ProvideAsync(CancellationToken cancellationToken = default) =>
            provide(cancellationToken);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
