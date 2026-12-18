using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;

using Beatport2Rss.Common.Miscellaneous.Interfaces;
using Beatport2Rss.Web.Components;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

using Microsoft.AspNetCore.Hosting;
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
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RememberedLogin_SurvivesHostRestart_AndRejectsExpiredOrRevokedSessions(bool stayActive, bool revoke)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var clock = new TestClock();
        var started = clock.UtcNow;
        var keys = Directory.CreateTempSubdirectory("beatport-web-keys-");
        using var api = new SessionsHandler
        {
            ExpectRememberMe = true,
            IdleTimeoutInDays = 3,
            AbsoluteExpiresAt = started.AddDays(10),
        };
        try
        {
            WebApplicationFactory<App> Configure(WebApplicationFactory<App> factory) => factory.WithWebHostBuilder(builder =>
                builder.UseSetting("DataProtectionKeyPath", keys.FullName)
                    .UseSetting("RedisOptions:Host", _redis.Hostname)
                    .UseSetting("RedisOptions:Port", _redis.GetMappedPublicPort(6379).ToString(System.Globalization.CultureInfo.InvariantCulture))
                    .UseSetting("RedisOptions:KeyPrefix", "test:remember:")
                    .UseSetting("RedisOptions:Password", Password)
                    .ConfigureServices(services => services.AddSingleton<IClock>(clock).PostConfigureAll<HttpClientFactoryOptions>(options =>
                        options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = api))));

            var options = new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                AllowAutoRedirect = false,
            };
            var login = new Uri("/login", UriKind.Relative);
            var app = new Uri("/app/feeds", UriKind.Relative);
            string cookie;
            await using (var firstFactory = new WebApplicationFactory<App>())
            await using (var firstHost = Configure(firstFactory))
            using (var firstClient = firstHost.CreateClient(options))
            {
                var page = await firstClient.GetStringAsync(login, cancellationToken);
                using var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["_handler"] = "LoginForm",
                    ["__RequestVerificationToken"] = GetToken(page),
                    ["EmailAddress"] = "listener@example.test",
                    ["Password"] = "password123",
                    ["RememberMe"] = "true",
                });
                using var response = await firstClient.PostAsync(login, form, cancellationToken);
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                var header = Assert.Single(response.Headers.GetValues("Set-Cookie"),
                    value => value.Contains(".AspNetCore.Cookies=", StringComparison.Ordinal));
                Assert.Contains("expires=", header, StringComparison.OrdinalIgnoreCase);
                Assert.Contains("samesite=lax", header, StringComparison.OrdinalIgnoreCase);
                cookie = header.Split(';')[0];
            }

            await using var restartedFactory = new WebApplicationFactory<App>();
            await using var restartedHost = Configure(restartedFactory);
            options.HandleCookies = false;
            using var restartedClient = restartedHost.CreateClient(options);
            restartedClient.DefaultRequestHeaders.Add("Cookie", cookie);
            clock.UtcNow = started.AddDays(stayActive ? 2 : 1);
            using (var restoredRequest = new HttpRequestMessage(HttpMethod.Get, app))
            {
                if (!stayActive)
                {
                    restoredRequest.Headers.Add("Sec-Purpose", "prefetch");
                }

                using var restored = await restartedClient.SendAsync(restoredRequest, cancellationToken);
                Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
            }

            if (stayActive)
            {
                await WaitUntilAsync(() => api.ActivityRequests == 1, cancellationToken);
                var expectedActivityRequests = 1;
                foreach (var day in new[] { 4, 6, 8, 9 })
                {
                    clock.UtcNow = started.AddDays(day);
                    using var active = await restartedClient.GetAsync(app, cancellationToken);
                    Assert.Equal(HttpStatusCode.OK, active.StatusCode);
                    expectedActivityRequests++;
                    await WaitUntilAsync(() => api.ActivityRequests == expectedActivityRequests, cancellationToken);
                }
            }
            else if (!revoke)
            {
                clock.UtcNow = started.AddDays(2);
                using var missing = await restartedClient.GetAsync(new Uri("/app/missing", UriKind.Relative), cancellationToken);
                Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
                Assert.Equal(0, api.ActivityRequests);
            }

            clock.UtcNow = revoke ? started.AddDays(1).AddMinutes(1) : started.AddDays(stayActive ? 10 : 3);
            api.Revoked = revoke;
            var attemptsBeforeExpiry = api.RefreshAttempts;
            using var expired = await restartedClient.GetAsync(app, cancellationToken);
            Assert.Equal(HttpStatusCode.Redirect, expired.StatusCode);
            Assert.Equal(attemptsBeforeExpiry, api.RefreshAttempts);
            if (revoke)
            {
                api.Revoked = false;
                using var replay = await restartedClient.GetAsync(app, cancellationToken);
                Assert.Equal(HttpStatusCode.Redirect, replay.StatusCode);
                Assert.Equal(attemptsBeforeExpiry, api.RefreshAttempts);
            }
        }
        finally
        {
            keys.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.NoContent, false, false, null)]
    [InlineData(HttpStatusCode.NoContent, true, false, "/APP/feeds/public/?culture=en")]
    [InlineData(HttpStatusCode.ServiceUnavailable, false, false, "/app/tags")]
    [InlineData(HttpStatusCode.Unauthorized, false, false, "/app/subscriptions")]
    [InlineData(HttpStatusCode.NoContent, true, true, "/app/feeds")]
    [InlineData(HttpStatusCode.ServiceUnavailable, false, true, "/app/tags")]
    public async Task Login_RecoversFromOutage_AndLogoutEndsLocalSession(
        HttpStatusCode firstDeletion, bool refreshDue, bool rememberMe, string? protectedPath)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        _api.ExpectRememberMe = rememberMe;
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

        var fields = new Dictionary<string, string>
        {
            ["_handler"] = "LoginForm",
            ["__RequestVerificationToken"] = token,
            ["EmailAddress"] = "listener@example.test",
            ["Password"] = "password123",
        };
        if (rememberMe)
        {
            fields["RememberMe"] = "true";
        }

        using var form = new FormUrlEncodedContent(fields);
        using var response = await client.PostAsync(login, form, cancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var destination = new Uri(client.BaseAddress!, response.Headers.Location!);
        Assert.Equal(protectedPath ?? "/app", destination.PathAndQuery);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"), value => value.Contains(".AspNetCore.Cookies=", StringComparison.Ordinal));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(rememberMe, cookie.Contains("expires=", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("max-age=", cookie, StringComparison.OrdinalIgnoreCase);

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
        await WaitUntilAsync(() => _api.DeleteAttempts > 0, cancellationToken);
        if (firstDeletion == HttpStatusCode.ServiceUnavailable)
        {
            Assert.False(_api.Deleted);
        }
        else
        {
            await WaitUntilAsync(() => _api.Deleted, cancellationToken);
        }

        var expectedAttempts = refreshDue ? 2 : firstDeletion == HttpStatusCode.Unauthorized ? 1 : 0;
        Assert.Equal(expectedAttempts, _api.RefreshAttempts);
        _api.Unavailable = false;
        using var after = await client.GetAsync(new Uri("/app", UriKind.Relative), cancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, after.StatusCode);

        using var replay = new HttpRequestMessage(HttpMethod.Get, new Uri("/app", UriKind.Relative));
        replay.Headers.Add("Cookie", cookie.Split(';')[0]);
        using var replayResponse = await client.SendAsync(replay, cancellationToken);
        Assert.Equal(HttpStatusCode.Redirect, replayResponse.StatusCode);
        await WaitUntilAsync(() => _api.Deleted, cancellationToken);
        Assert.Equal(expectedAttempts, _api.RefreshAttempts);
    }

    private static string GetToken(string page)
    {
        var match = TokenPattern().Match(page);
        Assert.True(match.Success);
        return match.Groups[1].Value;
    }

    private static async Task WaitUntilAsync(Func<bool> condition, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        while (!condition())
        {
            await Task.Delay(20, timeout.Token);
        }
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
        public bool Revoked { get; set; }
        public bool ExpectRememberMe { get; set; }
        public int IdleTimeoutInDays { get; init; } = 30;
        public DateTimeOffset AbsoluteExpiresAt { get; init; } = DateTimeOffset.UtcNow.AddDays(90);
        public int RefreshAttempts { get; private set; }
        public int ActivityRequests { get; private set; }
        public int DeleteAttempts { get; private set; }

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

                Assert.Equal(ExpectRememberMe, body.GetProperty("rememberMe").GetBoolean());
                return new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = JsonContent.Create(new
                    {
                        accessToken = "test-access",
                        refreshToken = "test-refresh",
                        expiresIn = 600,
                        persistentSession = ExpectRememberMe
                            ? new { idleTimeoutInDays = IdleTimeoutInDays, absoluteExpiresAt = AbsoluteExpiresAt }
                            : null,
                    }),
                };
            }

            if (request.RequestUri!.AbsolutePath == "/sessions/current/activity")
            {
                Assert.Equal(HttpMethod.Put, request.Method);
                ActivityRequests++;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            Assert.Equal("/sessions/current", request.RequestUri.AbsolutePath);
            Assert.Equal($"Bearer {_accessToken}", request.Headers.Authorization?.ToString());
            if (request.Method == HttpMethod.Put)
            {
                RefreshAttempts++;
            }

            if (request.Method == HttpMethod.Delete)
            {
                DeleteAttempts++;
            }

            if (Unavailable)
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            }

            if (Revoked)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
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
