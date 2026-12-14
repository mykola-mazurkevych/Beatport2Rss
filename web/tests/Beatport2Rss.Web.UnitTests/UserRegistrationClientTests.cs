using System.Net;
using System.Text.Json;

using Beatport2Rss.Web.Registration;

using Microsoft.Extensions.Logging.Abstractions;

using Xunit;

namespace Beatport2Rss.Web.UnitTests;

public sealed class UserRegistrationClientTests
{
    [Fact]
    public async Task Register_SendsRequestAndMapsCreated()
    {
        using var handler = new StubHandler();
        using var httpClient = CreateHttpClient(handler);
        var client = new UserRegistrationClient(httpClient, NullLogger<UserRegistrationClient>.Instance);

        var result = await client.RegisterAsync(
            new UserRegistrationRequest("user@example.test", "password123", "First", "Last", null),
            TestContext.Current.CancellationToken);

        Assert.Equal(RegistrationResult.Created, result);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("/users", request.Path);
        Assert.Equal("1.0", request.ApiVersion);
        using var body = JsonDocument.Parse(request.Body!);
        Assert.Equal("user@example.test", body.RootElement.GetProperty("emailAddress").GetString());
        Assert.Equal("password123", body.RootElement.GetProperty("password").GetString());
        Assert.Equal("First", body.RootElement.GetProperty("firstName").GetString());
        Assert.Equal("Last", body.RootElement.GetProperty("lastName").GetString());
        Assert.Equal(JsonValueKind.Null, body.RootElement.GetProperty("countryCode").ValueKind);
    }

    [Theory]
    [InlineData(HttpStatusCode.Conflict, "EmailAlreadyExists")]
    [InlineData(HttpStatusCode.BadRequest, "InvalidInput")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "Unavailable")]
    public async Task Register_MapsResponseStatus(HttpStatusCode statusCode, string expected)
    {
        using var handler = new StubHandler(statusCode);
        using var httpClient = CreateHttpClient(handler);
        var client = new UserRegistrationClient(httpClient, NullLogger<UserRegistrationClient>.Instance);

        var result = await client.RegisterAsync(
            new UserRegistrationRequest("user@example.test", "password123", string.Empty, string.Empty, null),
            TestContext.Current.CancellationToken);

        Assert.Equal(Enum.Parse<RegistrationResult>(expected), result);
    }

    [Fact]
    public async Task Register_ReturnsUnavailable_WhenApiIsDown()
    {
        using var handler = new StubHandler(throws: true);
        using var httpClient = CreateHttpClient(handler);
        var client = new UserRegistrationClient(httpClient, NullLogger<UserRegistrationClient>.Instance);

        var result = await client.RegisterAsync(
            new UserRegistrationRequest("user@example.test", "password123", string.Empty, string.Empty, null),
            TestContext.Current.CancellationToken);

        Assert.Equal(RegistrationResult.Unavailable, result);
    }

    private static HttpClient CreateHttpClient(StubHandler handler) =>
        new(handler, disposeHandler: false) { BaseAddress = new Uri("http://api.test/") };

    private sealed class StubHandler(HttpStatusCode status = HttpStatusCode.Created, bool throws = false)
        : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Path, string? Body, string? ApiVersion)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var content = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri!.AbsolutePath, content,
                request.Headers.TryGetValues("Api-Version", out var versions) ? versions.Single() : null));
            if (throws)
            {
                throw new HttpRequestException();
            }

            return new HttpResponseMessage(status);
        }
    }
}
