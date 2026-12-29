using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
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
    [Theory]
    [InlineData("Artist")]
    [InlineData("Label")]
    public async Task SearchAndRequest_UsesSessionAndForwardsSelectedResult(string searchType)
    {
        using var fixture = new ClientFixture(HttpStatusCode.Accepted, searchType: searchType);
        var token = TestContext.Current.CancellationToken;
        var user = await fixture.SignInAsync(token);
        var search = new SubscriptionSearch("A&B / house", searchType);

        var first = await fixture.Client.SearchAsync(user, search, 1, token);
        Assert.Equal("A&B", Assert.Single(first.Hits).Name);
        Assert.Equal(1, first.PageNumber);
        Assert.Null(first.PreviousPageNumber);
        Assert.Equal(2, first.NextPageNumber);

        var second = await fixture.Client.SearchAsync(user, search, first.NextPageNumber.GetValueOrDefault(), token);
        Assert.Equal(2, second.PageNumber);
        Assert.Equal(2, second.TotalPages);
        Assert.Equal(1, second.PreviousPageNumber);
        Assert.Null(second.NextPageNumber);
        var hit = Assert.Single(second.Hits);
        Assert.Equal("Other result", hit.Name);

        var previous = await fixture.Client.SearchAsync(user, search, second.PreviousPageNumber.GetValueOrDefault(), token);
        Assert.Equal(1, previous.PageNumber);
        Assert.Equal("A&B", Assert.Single(previous.Hits).Name);
        await fixture.Client.RequestAsync(user, hit, token);

        Assert.Equal(4, fixture.Requests);
    }

    [Theory]
    [InlineData(1, 0, null)]
    [InlineData(3, 2, 2)]
    public async Task Search_EmptyPageKeepsPaginationMetadata(int pageNumber, int totalPages, int? previousPageNumber)
    {
        using var fixture = new ClientFixture(HttpStatusCode.Accepted, totalPages: totalPages);
        var token = TestContext.Current.CancellationToken;
        var user = await fixture.SignInAsync(token);

        var page = await fixture.Client.SearchAsync(user, new SubscriptionSearch("A&B / house", "Label"), pageNumber, token);

        Assert.Empty(page.Hits);
        Assert.Equal(pageNumber, page.PageNumber);
        Assert.Equal(totalPages, page.TotalPages);
        Assert.Equal(previousPageNumber, page.PreviousPageNumber);
        Assert.Null(page.NextPageNumber);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task Search_PreservesApiError(HttpStatusCode status)
    {
        using var fixture = new ClientFixture(status, searchStatus: status);
        var token = TestContext.Current.CancellationToken;
        var user = await fixture.SignInAsync(token);

        var error = await Assert.ThrowsAsync<HttpRequestException>(
            () => fixture.Client.SearchAsync(user, new SubscriptionSearch("A&B / house", "Label"), 2, token));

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

        public ClientFixture(
            HttpStatusCode requestStatus,
            HttpStatusCode searchStatus = HttpStatusCode.OK,
            string searchType = "Label",
            int totalPages = 2)
        {
            _handler = new SubscriptionHandler(requestStatus, searchStatus, searchType, totalPages);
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

    private sealed class SubscriptionHandler(
        HttpStatusCode requestStatus,
        HttpStatusCode searchStatus,
        string searchType,
        int totalPages) : HttpMessageHandler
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
                Assert.Equal(searchType, document.RootElement.GetProperty("type").GetString());
                Assert.Equal(43, document.RootElement.GetProperty("beatportId").GetInt32());
                return new HttpResponseMessage(requestStatus);
            }

            Assert.Equal(HttpMethod.Get, request.Method);
            var query = QueryHelpers.ParseQuery(request.RequestUri.Query);
            Assert.Equal("A&B / house", query["search"].ToString());
            Assert.Equal(searchType, query["type"].ToString());
            Assert.False(query.ContainsKey("filterRequest"));
            Assert.False(query.ContainsKey("next"));
            Assert.False(query.ContainsKey("previous"));
            Assert.Equal("20", query["size"].ToString());
            var pageNumber = int.Parse(query["pageNumber"].ToString(), CultureInfo.InvariantCulture);
            SubscriptionHit[] hits = pageNumber switch
            {
                _ when pageNumber > totalPages => [],
                1 => [new SubscriptionHit("A&B", searchType, 42)],
                _ => [new SubscriptionHit("Other result", searchType, 43)],
            };

            var response = new HttpResponseMessage(searchStatus)
            {
                Content = JsonContent.Create(hits),
            };
            response.Headers.Add("X-Page-Number", pageNumber.ToString(CultureInfo.InvariantCulture));
            response.Headers.Add("X-Page-Total-Count", totalPages.ToString(CultureInfo.InvariantCulture));
            return response;
        }
    }
}
