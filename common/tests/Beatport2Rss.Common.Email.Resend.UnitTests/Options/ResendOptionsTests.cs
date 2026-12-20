using System.Net;
using System.Text;
using System.Text.Json;

using Beatport2Rss.Common.Email.Resend.Interfaces;
using Beatport2Rss.Common.Email.Resend.Models;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Resend;

using Xunit;

using EmailMessage = Beatport2Rss.Common.Email.Resend.Models.EmailMessage;

namespace Beatport2Rss.Common.Email.Resend.UnitTests.Options;

public sealed class ResendOptionsTests
{
    [Fact]
    public async Task AddResendEmail_SendsApplicationRenderedMessage()
    {
        var configuration = CreateConfiguration("test-token");
        var handlers = new List<CapturingHandler>();
        var services = new ServiceCollection().AddResendEmail(configuration);
        services.AddHttpClient<IResend, ResendClient>()
            .ConfigurePrimaryHttpMessageHandler(() =>
            {
                var handler = new CapturingHandler();
                handlers.Add(handler);
                return handler;
            });
        await using var provider = services.BuildServiceProvider();

        await provider.GetRequiredService<IEmailClient>().SendAsync(
            new EmailMessage(
                "Beatport2Rss <no-reply@example.test>",
                new EmailRecipient("user@example.test", "Test User"),
                new EmailContent(
                    "Confirm your email",
                    "<p>Confirm</p>",
                    "Confirm")),
            "confirmation/123",
            TestContext.Current.CancellationToken);

        var handler = Assert.Single(handlers);
        Assert.NotNull(handler.Body);
        using var payload = JsonDocument.Parse(handler.Body);
        Assert.Equal("Beatport2Rss <no-reply@example.test>", payload.RootElement.GetProperty("from").GetString());
        Assert.Equal("Test User <user@example.test>", payload.RootElement.GetProperty("to")[0].GetString());
        Assert.Equal("Confirm your email", payload.RootElement.GetProperty("subject").GetString());
        Assert.Equal("<p>Confirm</p>", payload.RootElement.GetProperty("html").GetString());
        Assert.Equal("Confirm", payload.RootElement.GetProperty("text").GetString());
        Assert.Equal("confirmation/123", handler.IdempotencyKey);
    }

    [Fact]
    public async Task AddResendEmail_ShouldValidateAndConfigureToken()
    {
        var configuration = CreateConfiguration("test-token");
        await using var provider = new ServiceCollection().AddResendEmail(configuration).BuildServiceProvider();

        await provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken);

        Assert.Equal("test-token", provider.GetRequiredService<IOptions<ResendClientOptions>>().Value.ApiToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task AddResendEmail_ShouldRejectMissingOrBlankTokenAtStartup(string? token)
    {
        var configuration = CreateConfiguration(token);
        await using var provider = new ServiceCollection().AddResendEmail(configuration).BuildServiceProvider();

        await Assert.ThrowsAsync<OptionsValidationException>(
            () => provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AddResendEmail_ShouldRequireResendSection()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddResendEmail(configuration));
    }

    private static IConfiguration CreateConfiguration(string? token)
    {
        var values = new Dictionary<string, string?> { ["ResendOptions:Other"] = "value" };
        if (token is not null)
        {
            values["ResendOptions:ApiToken"] = token;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? Body { get; private set; }
        public string? IdempotencyKey { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            IdempotencyKey = request.Headers.GetValues("Idempotency-Key").Single();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"id":"c3dcb630-9e41-4f90-bccc-87267425c12e"}""",
                    Encoding.UTF8,
                    "application/json"),
            };
        }
    }
}
