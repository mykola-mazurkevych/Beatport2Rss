using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

using Beatport2Rss.Web.Application;
using Beatport2Rss.Web.Infrastructure;
using Beatport2Rss.Web.Sessions;
using Beatport2Rss.Web.Subscriptions;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

using Xunit;

namespace Beatport2Rss.Web.UnitTests;

public sealed class SubscriptionClientTests
{
    [Fact]
    public async Task SearchAndRequest_UsesSessionAndForwardsSelectedResult()
    {
        using var fixture = new ClientFixture(HttpStatusCode.Accepted);
        var token = TestContext.Current.CancellationToken;
        var user = await fixture.SignInAsync(token);
        var search = new SubscriptionSearch("A&B / house", "label");

        var first = await fixture.Client.SearchAsync(user, search, null, token);
        Assert.Equal("A&B", Assert.Single(first.Hits).Name);
        Assert.NotNull(first.Next);
        var second = await fixture.Client.SearchAsync(user, search, first.Next, token);
        Assert.NotNull(second.Previous);
        Assert.Null(second.Next);
        var hit = Assert.Single(second.Hits);
        Assert.Equal("Other label", hit.Name);
        await fixture.Client.RequestAsync(user, hit, token);

        Assert.Equal(3, fixture.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task Search_PreservesApiError(HttpStatusCode status)
    {
        using var fixture = new ClientFixture(status, searchStatus: status);
        var token = TestContext.Current.CancellationToken;
        var user = await fixture.SignInAsync(token);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => fixture.Client.SearchAsync(user, new SubscriptionSearch("A&B / house", "label"), null, token));

        Assert.Equal(status, error.StatusCode);
    }

    [Fact]
    public async Task Request_RequiresAcceptance()
    {
        using var fixture = new ClientFixture(HttpStatusCode.OK);
        var token = TestContext.Current.CancellationToken;
        var user = await fixture.SignInAsync(token);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => fixture.Client.RequestAsync(user, new SubscriptionHit("Other label", "Label", 43), token));

        Assert.Equal(HttpStatusCode.OK, error.StatusCode);
    }

    private sealed class ClientFixture : IDisposable
    {
        private readonly LocalSessionCoordinator _coordinator = new();
        private readonly HttpClient _http;
        private readonly SessionTicketStore _sessions;
        private readonly SessionRefreshService _refresh;
        private readonly SubscriptionHandler _handler;

        public ClientFixture(HttpStatusCode requestStatus, HttpStatusCode searchStatus = HttpStatusCode.OK)
        {
            _handler = new SubscriptionHandler(requestStatus, searchStatus);
            _http = new HttpClient(_handler, disposeHandler: false) { BaseAddress = new Uri("https://api.example.test/") };
            var clock = TimeProvider.System;
            var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
            var storage = new ProtectedSessionTicketStorage(cache, new EphemeralDataProtectionProvider(), clock);
            _refresh = new SessionRefreshService(storage, new SessionClient(_http), _coordinator, clock);
            _sessions = new SessionTicketStore(storage, _refresh);
            Client = new SubscriptionClient(_http, _sessions);
        }

        public SubscriptionClient Client { get; }

        public int Requests => _handler.Requests;

        public async Task<ClaimsPrincipal> SignInAsync(CancellationToken token)
        {
            var identity = new ClaimsIdentity("Cookies");
            var properties = new AuthenticationProperties { ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1) };
            _refresh.SetTokens(properties, new SessionTokens("test-access", "test-refresh", 600));
            var key = await _sessions.StoreAsync(new AuthenticationTicket(new ClaimsPrincipal(identity), properties, "Cookies"));
            var ticket = await _sessions.RetrieveAsync(key, new DefaultHttpContext(), token);
            return Assert.IsType<AuthenticationTicket>(ticket).Principal;
        }

        public void Dispose()
        {
            _http.Dispose();
            _handler.Dispose();
            _coordinator.Dispose();
        }
    }

    private sealed class SubscriptionHandler(HttpStatusCode requestStatus, HttpStatusCode searchStatus) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            Assert.Equal("/subscriptions", request.RequestUri!.AbsolutePath);
            Assert.Equal("Bearer test-access", request.Headers.Authorization?.ToString());
            Assert.Equal("1.0", Assert.Single(request.Headers.GetValues("Api-Version")));
            if (request.Method == HttpMethod.Post)
            {
                using var document = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
                Assert.Equal("Label", document.RootElement.GetProperty("type").GetString());
                Assert.Equal(43, document.RootElement.GetProperty("beatportId").GetInt32());
                return new HttpResponseMessage(requestStatus);
            }

            Assert.Equal(HttpMethod.Get, request.Method);
            var query = QueryHelpers.ParseQuery(request.RequestUri.Query);
            Assert.Equal("A&B / house", query["search"].ToString());
            Assert.Equal("label", query["filterRequest"].ToString());
            Assert.Equal("20", query["size"].ToString());
            var second = query.TryGetValue("next", out var cursor);
            if (second)
            {
                Assert.Equal("test+/=", cursor.ToString());
            }

            var response = new HttpResponseMessage(searchStatus)
            {
                Content = new StringContent(
                    second
                        ? """[{"name":"Other label","type":"Label","beatportId":43}]"""
                        : """[{"name":"A&B","type":"Label","beatportId":42}]""",
                    Encoding.UTF8,
                    "application/json"),
            };
            response.Headers.Add(second ? "X-Page-Previous" : "X-Page-Next", "test+/=");
            return response;
        }
    }
}
