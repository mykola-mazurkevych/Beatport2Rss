using System.Net;
using System.Text.RegularExpressions;

using Beatport2Rss.Common.Miscellaneous.Interfaces;
using Beatport2Rss.Web.Components;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

using Xunit;

namespace Beatport2Rss.Web.IntegrationTests;

public sealed partial class LoginTests : IAsyncLifetime
{
    private const string Password = "test-only-redis-password";
    private readonly SessionsHandler _api = new();
    private readonly IContainer _redis = new ContainerBuilder("redis:8.4.10-alpine")
        .WithPortBinding(6379, assignRandomHostPort: true)
        .WithCommand("redis-server", "--requirepass", Password)
        .WithWaitStrategy(Wait.ForUnixContainer().UntilCommandIsCompleted(
            "sh", "-ec", $"REDISCLI_AUTH={Password} redis-cli --raw ping | grep -qx PONG"))
        .Build();

    public async ValueTask InitializeAsync() => await _redis.StartAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        _api.Dispose();
        await _redis.DisposeAsync();
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, false, null)]
    [InlineData(HttpStatusCode.NoContent, true, "/APP/feeds/public/?culture=en")]
    [InlineData(HttpStatusCode.ServiceUnavailable, false, "/app/tags")]
    [InlineData(HttpStatusCode.Unauthorized, false, "/app/subscriptions")]
    [InlineData(HttpStatusCode.NoContent, false, "/app/feeds/manage/test-feed")]
    public async Task Login_RecoversFromOutage_AndLogoutEndsLocalSession(
        HttpStatusCode firstDeletion, bool refreshDue, string? protectedPath)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        await using var factory = new WebApplicationFactory<App>();
        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("RedisOptions:Host", _redis.Hostname)
                .UseSetting("RedisOptions:Port", _redis.GetMappedPublicPort(6379).ToString(System.Globalization.CultureInfo.InvariantCulture))
                .UseSetting("RedisOptions:InstanceName", "test:web:")
                .UseSetting("RedisOptions:Password", Password)
                .ConfigureServices(services => services.AddSingleton<IClock>(clock).PostConfigureAll<HttpClientFactoryOptions>(options =>
                    options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = _api)));
        });
        using var client = host.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
        });

        var login = new Uri("/login", UriKind.Relative);
        if (protectedPath is not null)
        {
            using var challenge = await client.GetAsync(new Uri(protectedPath, UriKind.Relative), cancellationToken);
            Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
            login = challenge.Headers.Location!;
        }

        var page = await client.GetStringAsync(login, cancellationToken);
        var token = GetToken(page);
        using var rejectedForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["_handler"] = "LoginForm",
            ["__RequestVerificationToken"] = token,
            ["EmailAddress"] = "listener@example.test",
            ["Password"] = "invalid-password",
        });
        using var rejected = await client.PostAsync(login, rejectedForm, cancellationToken);
        var error = await rejected.Content.ReadAsStringAsync(cancellationToken);
        Assert.Contains("Incorrect email address or password.", error, StringComparison.Ordinal);
        Assert.DoesNotContain("invalid-password", error, StringComparison.Ordinal);

        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["_handler"] = "LoginForm",
            ["__RequestVerificationToken"] = token,
            ["EmailAddress"] = "listener@example.test",
            ["Password"] = "password123",
        });
        using var response = await client.PostAsync(login, form, cancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var destination = new Uri(client.BaseAddress!, response.Headers.Location!);
        Assert.Equal(protectedPath ?? "/app", destination.PathAndQuery);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.Contains(".AspNetCore.Cookies=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("expires=", cookie, StringComparison.OrdinalIgnoreCase);

        if (refreshDue)
        {
            clock.UtcNow = clock.UtcNow.AddMinutes(15);
        }

        _api.Unavailable = true;
        using var outage = await client.GetAsync(new Uri("/app", UriKind.Relative), cancellationToken);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, outage.StatusCode);
        Assert.Null(outage.Headers.Location);
        Assert.Equal(refreshDue ? 1 : 0, _api.RefreshAttempts);
        _api.Unavailable = false;
        var feeds = await client.GetStringAsync(new Uri("/app/feeds", UriKind.Relative), cancellationToken);
        Assert.Equal(refreshDue ? 2 : 0, _api.RefreshAttempts);
        Assert.Contains("listener@example.test", feeds, StringComparison.Ordinal);
        Assert.Contains("Create feed", feeds, StringComparison.Ordinal);
        Assert.DoesNotContain("test-refresh", feeds, StringComparison.Ordinal);

        using var appEntry = await client.GetAsync(new Uri("/app", UriKind.Relative), cancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, appEntry.StatusCode);
        Assert.EndsWith("/app/feeds", appEntry.Headers.Location!.ToString(), StringComparison.Ordinal);

        (string Path, string Link, string Heading, bool Expanded)[] destinations =
        [
            ("/app/feeds", "/app/feeds", "My Feeds", true),
            ("/APP/feeds/public/", "/app/feeds/public", "Public Feeds", true),
            ("/app/tags", "/app/tags", "Tags", false),
            ("/app/subscriptions", "/app/subscriptions", "Subscriptions", false),
        ];

        foreach (var (path, link, heading, expanded) in destinations)
        {
            var markup = await client.GetStringAsync(new Uri(path, UriKind.Relative), cancellationToken);
            Assert.Contains($"<h1>{heading}</h1>", markup, StringComparison.Ordinal);
            Assert.Contains($"href=\"{link}\" aria-current=\"page\"", markup, StringComparison.Ordinal);
            Assert.Equal(1, Regex.Count(markup, "aria-current=\"page\""));
            Assert.Equal(expanded, markup.Contains("<details open", StringComparison.Ordinal));
            foreach (var (_, menuLink, _, _) in destinations)
            {
                Assert.Contains($"href=\"{menuLink}\"", markup, StringComparison.Ordinal);
            }
        }

        var subscriptions = await client.GetStringAsync(new Uri("/app/subscriptions?culture=uk&ui-culture=uk", UriKind.Relative), cancellationToken);
        Assert.Contains("Назва на Beatport", WebUtility.HtmlDecode(subscriptions), StringComparison.Ordinal);
        Assert.Contains("value=\"artist\"", subscriptions, StringComparison.Ordinal);
        Assert.Contains("value=\"label\"", subscriptions, StringComparison.Ordinal);

        var publicFeeds = await client.GetStringAsync(new Uri("/app/feeds/public?culture=uk&ui-culture=uk", UriKind.Relative), cancellationToken);
        Assert.Contains("<h1>Публічні фіди</h1>", WebUtility.HtmlDecode(publicFeeds), StringComparison.Ordinal);

        using var invalid = await client.PostAsync(new Uri("/logout", UriKind.Relative), null, cancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.False(_api.Deleted);

        using var logoutForm = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = GetToken(feeds),
        });
        if (firstDeletion != HttpStatusCode.NoContent)
        {
            clock.UtcNow = clock.UtcNow.AddMinutes(15);
            _api.Unavailable = firstDeletion == HttpStatusCode.ServiceUnavailable;
            _api.Expired = firstDeletion == HttpStatusCode.Unauthorized;
        }

        using var logout = await client.PostAsync(new Uri("/logout", UriKind.Relative), logoutForm, cancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.Equal(firstDeletion != HttpStatusCode.ServiceUnavailable, _api.Deleted);
        var expectedAttempts = refreshDue ? 2 : firstDeletion == HttpStatusCode.Unauthorized ? 1 : 0;
        Assert.Equal(expectedAttempts, _api.RefreshAttempts);
        _api.Unavailable = false;
        using var after = await client.GetAsync(new Uri("/app", UriKind.Relative), cancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);

        using var replay = new HttpRequestMessage(HttpMethod.Get, new Uri("/app", UriKind.Relative));
        replay.Headers.Add("Cookie", cookie.Split(';')[0]);
        using var replayResponse = await client.SendAsync(replay, cancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, replayResponse.StatusCode);
        Assert.Equal(expectedAttempts, _api.RefreshAttempts);
    }

    private static string GetToken(string page)
    {
        var match = TokenPattern().Match(page);
        Assert.True(match.Success);
        return match.Groups[1].Value;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();

    private sealed class TestClock : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = DateTimeOffset.UtcNow;
        public DateOnly UtcToday => DateOnly.FromDateTime(UtcNow.DateTime);
    }

    private sealed class SessionsHandler : HttpMessageHandler
    {
        private string _accessToken = "test-access";

        public bool Deleted { get; private set; }
        public bool Unavailable { get; set; }
        public bool Expired { get; set; }
        public int RefreshAttempts { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.Equal("1.0", Assert.Single(request.Headers.GetValues("Api-Version")));
            if (request.Method == HttpMethod.Post)
            {
                Assert.Equal("/sessions", request.RequestUri!.AbsolutePath);
                var body = await request.Content!.ReadFromJsonAsync<System.Text.Json.JsonElement>(cancellationToken);
                Assert.Equal("listener@example.test", body.GetProperty("emailAddress").GetString());
                if (body.GetProperty("password").GetString() != "password123")
                {
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized);
                }

                return new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = JsonContent.Create(new { accessToken = "test-access", refreshToken = "test-refresh", expiresIn = 600 }),
                };
            }

            Assert.Equal("/sessions/current", request.RequestUri!.AbsolutePath);
            Assert.Equal($"Bearer {_accessToken}", request.Headers.Authorization?.ToString());
            if (request.Method == HttpMethod.Put)
            {
                RefreshAttempts++;
            }

            if (Unavailable)
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }

            if (request.Method == HttpMethod.Put)
            {
                Expired = false;
                _accessToken = "renewed";
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { accessToken = _accessToken, refreshToken = "next", expiresIn = 600 }),
                };
            }

            if (Expired)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            Deleted = request.Method == HttpMethod.Delete;
            return new HttpResponseMessage(Deleted ? HttpStatusCode.NoContent : HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { isExpired = false }),
            };
        }
    }
}
