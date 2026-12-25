using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

using Beatport2Rss.Web.Application;
using Beatport2Rss.Web.Infrastructure;
using Beatport2Rss.Web.Sessions;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

using Xunit;

namespace Beatport2Rss.Web.UnitTests;

public sealed class SessionTicketStoreTests
{
    [Fact]
    public async Task Retrieve_ReadsTicketWrittenBeforeExtraction()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        var protection = new EphemeralDataProtectionProvider();
        var storage = new ProtectedSessionTicketStorage(cache, protection, clock);
        var key = $"session:{Guid.NewGuid():N}";
        var properties = new AuthenticationProperties
        {
            ExpiresUtc = clock.UtcNow.AddHours(2),
            Items = { ["rotation_id"] = Guid.NewGuid().ToString("D"), ["access_token"] = "old-access" },
        };
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("Cookies")), properties, "Cookies");
        var data = protection.CreateProtector("SessionTicketStore").Protect(TicketSerializer.Default.Serialize(ticket));
        await cache.SetAsync(key, data, new DistributedCacheEntryOptions { AbsoluteExpiration = properties.ExpiresUtc }, cancellationToken);

        var result = await storage.ReadAsync(key, cancellationToken);

        Assert.NotNull(result);
        Assert.Equal("old-access", result.Properties.Items["access_token"]);
        Assert.Equal(properties.Items["rotation_id"], result.Properties.Items["rotation_id"]);
    }

    [Fact]
    public async Task Remove_WaitsForInFlightRefreshAndLeavesTicketDeleted()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var handler = new RefreshHandler(HttpStatusCode.OK);
        using var fixture = new SessionFixture(handler);
        var properties = new AuthenticationProperties { ExpiresUtc = fixture.Clock.UtcNow.AddHours(2) };
        fixture.Refresh.SetTokens(properties, new SessionTokens("old-access", "old-refresh", 600));
        var key = await fixture.Store.StoreAsync(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("Cookies")), properties, "Cookies"));
        fixture.Clock.UtcNow = fixture.Clock.UtcNow.AddMinutes(15);

        var retrieval = fixture.Store.RetrieveAsync(key, cancellationToken);
        await handler.Started.Task.WaitAsync(cancellationToken);
        var removal = fixture.Store.RemoveAsync(key);
        var removedBeforeRefreshCompleted = removal.IsCompleted;
        handler.Release.SetResult();
        await Task.WhenAll(retrieval, removal);

        Assert.False(removedBeforeRefreshCompleted);
        Assert.NotNull(await retrieval);
        Assert.Null(await fixture.Store.RetrieveAsync(key, cancellationToken));
    }

    [Fact]
    public async Task Retrieve_RejectsTicketWithoutRotationId()
    {
        using var handler = new RefreshHandler(HttpStatusCode.OK);
        using var fixture = new SessionFixture(handler);
        var properties = new AuthenticationProperties { ExpiresUtc = fixture.Clock.UtcNow.AddHours(2) };
        fixture.Refresh.SetTokens(properties, new SessionTokens("old-access", "old-refresh", 600));
        properties.Items.Remove("rotation_id");
        var key = await fixture.Store.StoreAsync(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("Cookies")), properties, "Cookies"));

        Assert.Null(await fixture.Store.RetrieveAsync(key, TestContext.Current.CancellationToken));
        Assert.Equal(0, handler.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task ConcurrentRequests_RefreshOnceAndShareOutcome(HttpStatusCode status)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var handler = new RefreshHandler(status);
        using var fixture = new SessionFixture(handler);
        var properties = new AuthenticationProperties { ExpiresUtc = fixture.Clock.UtcNow.AddHours(2) };
        fixture.Refresh.SetTokens(properties, new SessionTokens("old-access", "old-refresh", 600));
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("Cookies")), properties, "Cookies");
        var key = await fixture.Store.StoreAsync(ticket);
        var data = await fixture.Cache.GetAsync(key, cancellationToken);
        Assert.NotNull(data);
        Assert.DoesNotContain("old-refresh", Encoding.UTF8.GetString(data), StringComparison.Ordinal);
        Assert.NotNull(await fixture.Store.RetrieveAsync(key, cancellationToken));
        Assert.Equal(0, handler.Count);

        fixture.Clock.UtcNow = fixture.Clock.UtcNow.AddMinutes(15);
        var first = fixture.Store.RetrieveAsync(key, cancellationToken);
        var second = fixture.Store.RetrieveAsync(key, cancellationToken);
        handler.Release.SetResult();
        var results = await Task.WhenAll(first, second);

        Assert.Equal(1, handler.Count);
        if (status == HttpStatusCode.OK)
        {
            Assert.All(results, result => Assert.Equal("new-access", result?.Properties.Items["access_token"]));
            await fixture.Store.RemoveAsync(key);
        }
        else
        {
            Assert.All(results, Assert.Null);
        }

        Assert.Null(await fixture.Cache.GetAsync(key, cancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InterruptedRotation_RetriesWithPersistedRotationId(bool loseResponse)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var handler = new RefreshHandler(HttpStatusCode.OK) { LoseFirstResponse = loseResponse };
        handler.Release.SetResult();
        using var fixture = new SessionFixture(handler);
        var properties = new AuthenticationProperties { ExpiresUtc = fixture.Clock.UtcNow.AddHours(2) };
        fixture.Refresh.SetTokens(properties, new SessionTokens("old-access", "old-refresh", 600));
        var key = await fixture.Store.StoreAsync(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("Cookies")), properties, "Cookies"));
        fixture.Clock.UtcNow = fixture.Clock.UtcNow.AddMinutes(15);

        if (loseResponse)
        {
            Assert.Null(await fixture.Store.RetrieveAsync(key, cancellationToken));
        }
        else
        {
            // A failed cache write leaves the original protected ticket in Redis.
            var original = await fixture.Cache.GetAsync(key, cancellationToken);
            Assert.NotNull(original);
            Assert.NotNull(await fixture.Store.RetrieveAsync(key, cancellationToken));
            await fixture.Cache.SetAsync(key, original, cancellationToken);
        }

        var recovered = await fixture.Store.RetrieveAsync(key, cancellationToken);
        Assert.NotNull(recovered);
        Assert.Equal("new-refresh", recovered.Properties.Items["refresh_token"]);
        Assert.Equal(2, handler.Count);
        Assert.NotEqual(properties.Items["rotation_id"], recovered.Properties.Items["rotation_id"]);
    }

    private sealed class SessionFixture : IDisposable
    {
        private readonly HttpClient _http;
        private readonly LocalSessionCoordinator _coordinator = new();

        public SessionFixture(RefreshHandler handler)
        {
            _http = new HttpClient(handler, disposeHandler: false) { BaseAddress = new Uri("https://api.example.test") };
            var storage = new ProtectedSessionTicketStorage(Cache, new EphemeralDataProtectionProvider(), Clock);
            Refresh = new SessionRefreshService(storage, new SessionClient(_http), _coordinator, Clock);
            Store = new SessionTicketStore(storage, Refresh);
        }

        public TestClock Clock { get; } = new();
        public MemoryDistributedCache Cache { get; } = new(Options.Create(new MemoryDistributedCacheOptions()));
        public SessionRefreshService Refresh { get; }
        public SessionTicketStore Store { get; }

        public void Dispose()
        {
            _http.Dispose();
            _coordinator.Dispose();
        }
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => UtcNow;
    }

    private sealed class RefreshHandler(HttpStatusCode status) : HttpMessageHandler
    {
        private Guid? _rotationId;

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Count { get; private set; }
        public bool LoseFirstResponse { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            Assert.Equal(HttpMethod.Put, request.Method);
            Assert.Equal("/sessions/current", request.RequestUri!.AbsolutePath);
            Assert.Equal("Bearer old-access", request.Headers.Authorization?.ToString());
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            Assert.Equal("old-refresh", body.RootElement.GetProperty("refreshToken").GetString());
            var rotationId = body.RootElement.GetProperty("rotationId").GetGuid();
            _rotationId ??= rotationId;
            Assert.Equal(_rotationId, rotationId);
            if (LoseFirstResponse && Count == 1)
            {
                throw new HttpRequestException("Response lost after rotation.");
            }

            Started.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(status)
            {
                Content = JsonContent.Create(new { accessToken = "new-access", refreshToken = "new-refresh", expiresIn = 600 }),
            };
        }
    }
}
