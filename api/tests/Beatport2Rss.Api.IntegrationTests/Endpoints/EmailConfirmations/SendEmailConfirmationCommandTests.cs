using System.Net;
using System.Text;
using System.Text.Json;

using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Options;
using Beatport2Rss.Api.Application.ReadModels.EmailConfirmations;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Infrastructure;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Miscellaneous.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

using IResend = Resend.IResend;
using ResendClient = Resend.ResendClient;

namespace Beatport2Rss.Api.IntegrationTests.Endpoints.EmailConfirmations;

public sealed class SendEmailConfirmationCommandTests
{
    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData(null)]
    public async Task HandleAsync_RendersAndSendsConfirmationEmail(string? firstName)
    {
        var now = new DateTimeOffset(2026, 11, 30, 14, 0, 0, TimeSpan.FromHours(2));
        var id = EmailConfirmationId.Create(Guid.NewGuid());
        var cancellationToken = TestContext.Current.CancellationToken;
        var repository = new Mock<IEmailConfirmationQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.FindAsync(id, cancellationToken))
            .ReturnsAsync(new EmailConfirmationReadModel(
                id,
                firstName,
                null,
                EmailAddress.Create("user@example.test"),
                now.AddHours(24),
                null));
        var clock = new Mock<IClock>(MockBehavior.Strict);
        clock.SetupGet(value => value.UtcNow).Returns(now);
        var handlers = new List<CapturingHandler>();
        var configuration = new ConfigurationBuilder()
            .AddJsonFile("appsettings.json")
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ApiDbContext"] = "Host=localhost;Database=test",
                ["RabbitMQOptions:HostName"] = "localhost",
                ["JwtOptions:Issuer"] = "test",
                ["RefreshTokenOptions:RotationKey"] = "test",
                ["ResendOptions:ApiToken"] = "test-token",
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(configuration);
        services.AddHttpClient<IResend, ResendClient>()
            .ConfigurePrimaryHttpMessageHandler(() =>
            {
                var handler = new CapturingHandler();
                handlers.Add(handler);
                return handler;
            });
        await using var provider = services.BuildServiceProvider();
        var options = Microsoft.Extensions.Options.Options.Create(new EmailConfirmationOptions
        {
            IsEnabled = true,
            LifetimeInHours = 24,
            From = "Beatport2Rss <no-reply@example.test>",
            Uri = new Uri("https://example.test/a&b/confirm-email/"),
        });

        await new SendEmailConfirmationCommandHandler(
                repository.Object,
                provider.GetRequiredService<IEmailSender>(),
                clock.Object,
                options)
            .HandleAsync(new SendEmailConfirmationCommand(id.Value), cancellationToken);

        var handler = Assert.Single(handlers);
        Assert.NotNull(handler.Body);
        using var payload = JsonDocument.Parse(handler.Body);
        Assert.Equal("Beatport2Rss <no-reply@example.test>", payload.RootElement.GetProperty("from").GetString());
        Assert.Contains("user@example.test", payload.RootElement.GetProperty("to")[0].GetString(), StringComparison.Ordinal);
        Assert.Equal("Confirm your Beatport2Rss email address", payload.RootElement.GetProperty("subject").GetString());
        var html = payload.RootElement.GetProperty("html").GetString();
        var text = payload.RootElement.GetProperty("text").GetString();
        Assert.NotNull(html);
        Assert.NotNull(text);
        var link = $"https://example.test/a&b/confirm-email/{id}";
        Assert.Contains($"href=\"https://example.test/a&amp;b/confirm-email/{id}\"", html, StringComparison.Ordinal);
        Assert.Contains(link, text, StringComparison.Ordinal);
        Assert.Contains("2026-12-01 12:00 UTC", html, StringComparison.Ordinal);
        Assert.Contains("2026-12-01 12:00 UTC", text, StringComparison.Ordinal);
        Assert.Contains("24 hours", html, StringComparison.Ordinal);
        if (firstName is null)
        {
            Assert.Contains("<p>Hello,</p>", html, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html, StringComparison.Ordinal);
            Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
            Assert.Contains(firstName, text, StringComparison.Ordinal);
        }

        Assert.Equal(id.ToString(), handler.IdempotencyKey);
        repository.VerifyAll();
        clock.VerifyAll();
    }

    private sealed class CapturingHandler : HttpMessageHandler
    {
        public string? Body { get; private set; }
        public string? IdempotencyKey { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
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
