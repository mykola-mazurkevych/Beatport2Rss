using System.Net;
using System.Reflection;

using Beatport2Rss.Web.Components.Pages;
using Beatport2Rss.Web.EmailConfirmations;

using Microsoft.AspNetCore.Components;

using Xunit;

namespace Beatport2Rss.Web.UnitTests;

public sealed class EmailConfirmationClientTests
{
    private static readonly Guid Id = Guid.Parse("11111111-2222-3333-4444-555555555555");

    [Fact]
    public void Page_RouteMatchesSenderLinkSegment()
    {
        var route = typeof(ConfirmEmail).GetCustomAttribute<RouteAttribute>();

        Assert.Equal("/confirm-email/{Id:guid}", route?.Template);
    }

    [Fact]
    public async Task GetState_UsesOnlyGetAndMapsPendingToReady()
    {
        using var handler = new StubHandler(HttpStatusCode.OK, """{"isExpired":false,"isConfirmed":false}""");
        using var httpClient = CreateHttpClient(handler);

        var state = await new EmailConfirmationClient(httpClient).GetStateAsync(Id);

        Assert.Equal(ConfirmationState.Ready, state);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, request.Method);
        Assert.Equal($"/email-confirmations/{Id:D}", request.Path);
        Assert.Equal("1.0", request.ApiVersion);
    }

    [Theory]
    [InlineData("""{"isExpired":false,"isConfirmed":true}""", "Confirmed")]
    [InlineData("""{"isExpired":true,"isConfirmed":false}""", "Invalid")]
    [InlineData("""{}""", "Unavailable")]
    public async Task GetState_MapsResource(string body, string expected)
    {
        using var handler = new StubHandler(HttpStatusCode.OK, body);
        using var httpClient = CreateHttpClient(handler);
        var state = await new EmailConfirmationClient(httpClient).GetStateAsync(Id);

        Assert.Equal(Enum.Parse<ConfirmationState>(expected), state);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "Invalid")]
    [InlineData(HttpStatusCode.BadRequest, "Invalid")]
    [InlineData(HttpStatusCode.InternalServerError, "Unavailable")]
    public async Task GetState_MapsErrors(HttpStatusCode status, string expected)
    {
        using var handler = new StubHandler(status);
        using var httpClient = CreateHttpClient(handler);
        var state = await new EmailConfirmationClient(httpClient).GetStateAsync(Id);

        Assert.Equal(Enum.Parse<ConfirmationState>(expected), state);
    }

    [Fact]
    public async Task GetState_ReturnsUnavailable_WhenApiIsDown()
    {
        using var handler = new StubHandler(throws: true);
        using var httpClient = CreateHttpClient(handler);
        var state = await new EmailConfirmationClient(httpClient).GetStateAsync(Id);

        Assert.Equal(ConfirmationState.Unavailable, state);
    }

    [Fact]
    public async Task Confirm_PutsConfirmedTrue()
    {
        using var handler = new StubHandler(HttpStatusCode.NoContent);
        using var httpClient = CreateHttpClient(handler);

        var state = await new EmailConfirmationClient(httpClient).ConfirmAsync(Id);

        Assert.Equal(ConfirmationState.Confirmed, state);
        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Put, request.Method);
        Assert.Equal($"/email-confirmations/{Id:D}", request.Path);
        Assert.Equal("1.0", request.ApiVersion);
        Assert.Equal("""{"isConfirmed":true}""", request.Body);
    }

    [Fact]
    public async Task Confirm_ReturnsUnavailable_WhenOutcomeIsUncertain()
    {
        using var handler = new StubHandler(throws: true);
        using var httpClient = CreateHttpClient(handler);
        var state = await new EmailConfirmationClient(httpClient).ConfirmAsync(Id);

        Assert.Equal(ConfirmationState.Unavailable, state);
    }

    private static HttpClient CreateHttpClient(StubHandler handler) =>
        new(handler, disposeHandler: false) { BaseAddress = new Uri("http://api.test/") };

    private sealed class StubHandler(HttpStatusCode status = HttpStatusCode.OK, string body = "", bool throws = false)
        : HttpMessageHandler
    {
        public List<(HttpMethod Method, string Path, string? Body, string? ApiVersion)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var content = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method, request.RequestUri!.AbsolutePath, content,
                request.Headers.TryGetValues("Api-Version", out var versions) ? versions.Single() : null));
            if (throws)
            {
                throw new HttpRequestException();
            }

            return new HttpResponseMessage(status)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
            };
        }
    }
}


