using System.Net;
using System.Text;
using Beatport2Rss.Web.Components.Pages;
using Beatport2Rss.Web.UserPlans;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Beatport2Rss.Web.UnitTests;

public sealed class UserPlanClientTests
{
    private static readonly string[] s_planNames = ["First", "Second"];
    private static readonly string[] s_pageRequests = ["/user-plans", "/user-plans?next=cursor%2Bvalue"];

    [Fact]
    public async Task List_LoadsPublicPlansWithApiVersion()
    {
        using var handler = new StubHandler(HttpStatusCode.OK, """[{"id":"11111111-2222-3333-4444-555555555555","name":"Demo","maxFeedsPerUser":1,"maxSubscriptionsPerFeed":null}]""");
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };

        var plan = Assert.Single(await new UserPlanClient(http).ListAsync(TestContext.Current.CancellationToken));

        Assert.Equal("/user-plans", handler.Path);
        Assert.Equal("1.0", handler.ApiVersion);
        Assert.Equal("Demo", plan.Name);
        Assert.Equal(1, plan.MaxFeedsPerUser);
        Assert.Null(plan.MaxSubscriptionsPerFeed);
    }

    [Fact]
    public async Task List_LoadsAllPages()
    {
        var requests = new List<string>();
        using var handler = new PagingHandler((request, index) =>
        {
            requests.Add(request.RequestUri!.PathAndQuery);
            Assert.Equal("1.0", request.Headers.GetValues("Api-Version").Single());
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(index == 0
                    ? """[{"id":"11111111-2222-3333-4444-555555555555","name":"First","maxFeedsPerUser":1,"maxSubscriptionsPerFeed":null}]"""
                    : """[{"id":"22222222-2222-3333-4444-555555555555","name":"Second","maxFeedsPerUser":null,"maxSubscriptionsPerFeed":5}]""",
                    Encoding.UTF8, "application/json")
            };
            if (index == 0)
            {
                response.Headers.Add("X-Page-Next", "cursor+value");
            }

            return response;
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };

        var plans = await new UserPlanClient(http).ListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(s_planNames, plans.Select(plan => plan.Name));
        Assert.Equal(s_pageRequests, requests);
    }

    [Fact]
    public async Task List_RejectsRepeatedCursors()
    {
        using var handler = new PagingHandler((_, _) =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""[{"id":"11111111-2222-3333-4444-555555555555","name":"Demo","maxFeedsPerUser":1,"maxSubscriptionsPerFeed":null}]""", Encoding.UTF8, "application/json")
            };
            response.Headers.Add("X-Page-Next", "same");
            return response;
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };

        await Assert.ThrowsAsync<HttpRequestException>(() => new UserPlanClient(http).ListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task List_PropagatesFailureOnLaterPage()
    {
        using var handler = new PagingHandler((_, index) =>
        {
            var response = new HttpResponseMessage(index == 0 ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent("""[{"id":"11111111-2222-3333-4444-555555555555","name":"Demo","maxFeedsPerUser":1,"maxSubscriptionsPerFeed":null}]""", Encoding.UTF8, "application/json")
            };
            if (index == 0)
            {
                response.Headers.Add("X-Page-Next", "next");
            }

            return response;
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };

        await Assert.ThrowsAsync<HttpRequestException>(() => new UserPlanClient(http).ListAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """[{"id":"11111111-2222-3333-4444-555555555555","name":"Demo","maxFeedsPerUser":1,"maxSubscriptionsPerFeed":null}]""", "Unlimited")]
    [InlineData(HttpStatusCode.OK, "[]", "No plans are currently available.")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", "Plans are temporarily unavailable.")]
    [InlineData(HttpStatusCode.OK, "null", "Plans are temporarily unavailable.")]
    [InlineData(HttpStatusCode.OK, "[{}]", "Plans are temporarily unavailable.")]
    public async Task Page_RendersPlansEmptyOrUnavailable(HttpStatusCode status, string body, string expected)
    {
        using var handler = new StubHandler(status, body);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("http://api.test/") };
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLocalization();
        services.AddSingleton(new UserPlanClient(http));
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());

        var html = await renderer.Dispatcher.InvokeAsync(async () =>
            (await renderer.RenderComponentAsync<Plans>()).ToHtmlString());

        Assert.Contains(expected, html, StringComparison.Ordinal);
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? Path { get; private set; }
        public string? ApiVersion { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Path = request.RequestUri!.AbsolutePath;
            ApiVersion = request.Headers.GetValues("Api-Version").Single();
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
        }

    }

    private sealed class PagingHandler(Func<HttpRequestMessage, int, HttpResponseMessage> respond) : HttpMessageHandler
    {
        private int _index;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request, _index++));
    }
}
