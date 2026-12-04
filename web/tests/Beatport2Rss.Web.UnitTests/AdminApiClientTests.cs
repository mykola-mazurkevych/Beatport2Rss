using System.Net;
using System.Text;
using Beatport2Rss.Web.Administration;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace Beatport2Rss.Web.UnitTests;

public sealed class AdminApiClientTests
{
    [Fact]
    public async Task Login_SendsCredentialsToSessionEndpoint()
    {
        using var handler = new StubHandler(HttpStatusCode.Created, """{"accessToken":"test-token","expiresIn":60}""");
        using var http = new HttpClient(handler);
        http.BaseAddress = new Uri("http://api.test/");
        var session = await new AdminApiClient(http).LoginAsync("admin@example.test", "password", CancellationToken.None);

        Assert.Equal("test-token", session?.AccessToken);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("/sessions", handler.Path);
        Assert.Equal("""{"emailAddress":"admin@example.test","password":"password"}""", handler.Body);
    }

    [Fact]
    public async Task Assign_UsesBearerAndPlanContract()
    {
        var user = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var plan = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        using var handler = new StubHandler(HttpStatusCode.NoContent, "");
        using var http = new HttpClient(handler);
        http.BaseAddress = new Uri("http://api.test/");
        var status = await new AdminApiClient(http).AssignAsync(user, plan, "test-token", CancellationToken.None);

        Assert.Equal(HttpStatusCode.NoContent, status);
        Assert.Equal(HttpMethod.Put, handler.Method);
        Assert.Equal($"/users/{user:D}/plan", handler.Path);
        Assert.Equal("Bearer", handler.AuthorizationScheme);
        Assert.Equal("test-token", handler.AuthorizationParameter);
        Assert.Equal($$"""{"userPlanId":"{{plan:D}}"}""", handler.Body);
    }

    [Fact]
    public async Task Plans_DeserializeNullableLimitsAndPreserveForbidden()
    {
        using var handler = new StubHandler(HttpStatusCode.OK, """[{"id":"aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee","name":"Unlimited","maxFeedsPerUser":null,"maxSubscriptionsPerFeed":null,"isHidden":false}]""");
        using var http = new HttpClient(handler);
        http.BaseAddress = new Uri("http://api.test/");
        (HttpStatusCode status, AdminPlan[]? plans) = await new AdminApiClient(http).GetAsync<AdminPlan[]>("admin/user-plans", "test-token", CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("/admin/user-plans", handler.Path);
        Assert.Null(Assert.Single(plans!).MaxFeedsPerUser);
        Assert.Equal("Bearer", handler.AuthorizationScheme);
        Assert.Equal("test-token", handler.AuthorizationParameter);

        handler.Status = HttpStatusCode.Forbidden;
        (HttpStatusCode forbidden, AdminPlan[]? result) = await new AdminApiClient(http).GetAsync<AdminPlan[]>("admin/user-plans", "test-token", CancellationToken.None);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden);
        Assert.Null(result);
    }

    [Fact]
    public void SessionStore_UsesOpaqueRandomIdsAndRemovesSessions()
    {
        using var sessions = new AdminSessionStore();
        var id = sessions.Create("test-token", 60);
        var context = new DefaultHttpContext();
        context.Request.Headers.Cookie = $"{AdminSessionStore.CookieName}={id}";

        Assert.Equal(64, id.Length);
        Assert.DoesNotContain("test-token", id, StringComparison.Ordinal);
        Assert.Equal("test-token", sessions.Get(context));
        sessions.Remove(context);
        Assert.Null(sessions.Get(context));
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = status;
        public HttpMethod? Method { get; private set; }
        public string? Path { get; private set; }
        public string? Body { get; private set; }
        public string? AuthorizationScheme { get; private set; }
        public string? AuthorizationParameter { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Method = request.Method;
            Path = request.RequestUri?.AbsolutePath;
            AuthorizationScheme = request.Headers.Authorization?.Scheme;
            AuthorizationParameter = request.Headers.Authorization?.Parameter;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(Status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
