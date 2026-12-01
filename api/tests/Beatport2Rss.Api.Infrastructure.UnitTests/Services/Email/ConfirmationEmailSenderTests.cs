using Beatport2Rss.Api.Application.Interfaces.Services.Email;
using Beatport2Rss.Api.Infrastructure.Services.Email;
using Beatport2Rss.Common.Email;
using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Models;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.UnitTests.Services.Email;

public sealed class ConfirmationEmailSenderTests
{
    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData(null)]
    public async Task SendAsync_RendersAndSendsConfirmationEmail(string? recipientName)
    {
        var client = new CapturingEmailClient();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ResendOptions:ApiToken"] = "test-token",
        }).Build();
        await using var provider = new ServiceCollection().AddEmailClient(configuration).BuildServiceProvider();
        var sender = new ConfirmationEmailSender(
            client,
            provider.GetRequiredService<IEmailTemplateLoader>(),
            provider.GetRequiredService<IEmailTemplateRenderer>());
        var data = new ConfirmationEmailData(
            "Beatport2Rss <no-reply@example.test>",
            "user@example.test",
            recipientName,
            "https://example.test/confirm?token=id&source=email",
            new DateTimeOffset(2026, 11, 30, 14, 0, 0, TimeSpan.FromHours(2)),
            24);
        var cancellationToken = TestContext.Current.CancellationToken;

        await sender.SendAsync(data, "confirmation/123", cancellationToken);

        var message = Assert.Single(client.Messages);
        Assert.Equal(data.Sender, message.Sender);
        Assert.Equal(new EmailRecipient(data.RecipientAddress, recipientName), message.Recipient);
        Assert.Equal("Confirm your Beatport2Rss email address", message.Content.Subject);
        Assert.Contains("href=\"https://example.test/confirm?token=id&amp;source=email\"", message.Content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains(data.ConfirmationLink, message.Content.TextBody, StringComparison.Ordinal);
        Assert.Contains("2026-11-30 12:00 UTC", message.Content.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("2026-11-30 12:00 UTC", message.Content.TextBody, StringComparison.Ordinal);
        Assert.Contains("24 hours", message.Content.HtmlBody, StringComparison.Ordinal);
        if (recipientName is null)
        {
            Assert.Contains("<p>Hello,</p>", message.Content.HtmlBody, StringComparison.Ordinal);
            Assert.Contains("Hello,", message.Content.TextBody, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", message.Content.HtmlBody, StringComparison.Ordinal);
            Assert.DoesNotContain("<script>", message.Content.HtmlBody, StringComparison.Ordinal);
            Assert.Contains(recipientName, message.Content.TextBody, StringComparison.Ordinal);
        }

        Assert.Equal("confirmation/123", client.IdempotencyKey);
        Assert.Equal(cancellationToken, client.CancellationToken);
    }

    private sealed class CapturingEmailClient : IEmailClient
    {
        public List<EmailMessage> Messages { get; } = [];
        public string? IdempotencyKey { get; private set; }
        public CancellationToken CancellationToken { get; private set; }

        public Task SendAsync(
            EmailMessage message,
            string? idempotencyKey = null,
            CancellationToken cancellationToken = default)
        {
            Messages.Add(message);
            IdempotencyKey = idempotencyKey;
            CancellationToken = cancellationToken;
            return Task.CompletedTask;
        }
    }
}
