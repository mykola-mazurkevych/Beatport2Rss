using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

using Beatport2Rss.Common.Miscellaneous.Interfaces;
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
    public async Task Retrieve_RejectsTicketWithoutRotationId()
    {
        var clock = new TestClock();
        var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var handler = new RefreshHandler(HttpStatusCode.OK);
        using var http = new HttpClient(handler);
        http.BaseAddress = new Uri("https://api.example.test");
        using var store = new SessionTicketStore(cache, new EphemeralDataProtectionProvider(), new SessionClient(http), clock);
        var properties = new AuthenticationProperties { ExpiresUtc = clock.UtcNow.AddHours(2) };
        store.SetTokens(properties, new SessionTokens("old-access", "old-refresh", 600));
        properties.Items.Remove("rotation_id");
        var key = await store.StoreAsync(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("Cookies")), properties, "Cookies"));

        Assert.Null(await store.RetrieveAsync(key, TestContext.Current.CancellationToken));
        Assert.Equal(0, handler.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task ConcurrentRequests_RefreshOnceAndShareOutcome(HttpStatusCode status)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var handler = new RefreshHandler(status);
        using var http = new HttpClient(handler);
        http.BaseAddress = new Uri("https://api.example.test");
        using var store = new SessionTicketStore(cache, new EphemeralDataProtectionProvider(), new SessionClient(http), clock);
        var properties = new AuthenticationProperties { ExpiresUtc = clock.UtcNow.AddHours(2) };
        store.SetTokens(properties, new SessionTokens("old-access", "old-refresh", 600));
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("Cookies")), properties, "Cookies");
        var key = await store.StoreAsync(ticket);
        var data = await cache.GetAsync(key, cancellationToken);
        Assert.NotNull(data);
        Assert.DoesNotContain("old-refresh", Encoding.UTF8.GetString(data), StringComparison.Ordinal);
        Assert.NotNull(await store.RetrieveAsync(key, cancellationToken));
        Assert.Equal(0, handler.Count);

        clock.UtcNow = clock.UtcNow.AddMinutes(15);
        var first = store.RetrieveAsync(key, cancellationToken);
        var second = store.RetrieveAsync(key, cancellationToken);
        handler.Release.SetResult();
        var results = await Task.WhenAll(first, second);

        Assert.Equal(1, handler.Count);
        if (status == HttpStatusCode.OK)
        {
            Assert.All(results, result => Assert.Equal("new-access", result?.Properties.Items["access_token"]));
            await store.RemoveAsync(key);
        }
        else
        {
            Assert.All(results, Assert.Null);
        }

        Assert.Null(await cache.GetAsync(key, cancellationToken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InterruptedRotation_RetriesWithPersistedRotationId(bool loseResponse)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));
        using var handler = new RefreshHandler(HttpStatusCode.OK) { LoseFirstResponse = loseResponse };
        handler.Release.SetResult();
        using var http = new HttpClient(handler);
        http.BaseAddress = new Uri("https://api.example.test");
        using var store = new SessionTicketStore(cache, new EphemeralDataProtectionProvider(), new SessionClient(http), clock);
        var properties = new AuthenticationProperties { ExpiresUtc = clock.UtcNow.AddHours(2) };
        store.SetTokens(properties, new SessionTokens("old-access", "old-refresh", 600));
        var key = await store.StoreAsync(new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity("Cookies")), properties, "Cookies"));
        clock.UtcNow = clock.UtcNow.AddMinutes(15);

        if (loseResponse)
        {
            Assert.Null(await store.RetrieveAsync(key, cancellationToken));
        }
        else
        {
            // A failed cache write leaves the original protected ticket in Redis.
            var original = await cache.GetAsync(key, cancellationToken);
            Assert.NotNull(original);
            Assert.NotNull(await store.RetrieveAsync(key, cancellationToken));
            await cache.SetAsync(key, original, cancellationToken);
        }

        var recovered = await store.RetrieveAsync(key, cancellationToken);
        Assert.NotNull(recovered);
        Assert.Equal("new-refresh", recovered.Properties.Items["refresh_token"]);
        Assert.Equal(2, handler.Count);
        Assert.NotEqual(properties.Items["rotation_id"], recovered.Properties.Items["rotation_id"]);
    }

    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
        public DateOnly UtcToday => DateOnly.FromDateTime(UtcNow.DateTime);
    }

    private sealed class RefreshHandler(HttpStatusCode status) : HttpMessageHandler
    {
        private Guid? _rotationId;

        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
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

            await Release.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(status)
            {
                Content = JsonContent.Create(new { accessToken = "new-access", refreshToken = "new-refresh", expiresIn = 600 }),
            };
        }
    }
}
