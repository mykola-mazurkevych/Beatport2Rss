using System.Net;
using System.Text;
using System.Text.Json;

using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Application.Interfaces.Persistence;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Options;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations;
using Beatport2Rss.Api.Application.UseCases.EmailConfirmations.Commands;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Services.EmailConfirmations;
using Beatport2Rss.Common.Domain.Exceptions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.Email;
using Beatport2Rss.Common.IntegrationEvents.EmailConfirmations;
using Beatport2Rss.Common.IntegrationEvents.Users;
using Beatport2Rss.Common.Miscellaneous.Exceptions;
using Beatport2Rss.Common.Miscellaneous.Interfaces;
using Beatport2Rss.Common.Wolverine.Extensions;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Resend;

using Wolverine;
using Wolverine.RabbitMQ;

using Xunit;

using DeliveryConfirmationOptions = Beatport2Rss.Api.Infrastructure.Options.EmailConfirmationOptions;

namespace Beatport2Rss.Api.Infrastructure.UnitTests.Services.EmailConfirmations;

public sealed class ConfirmationEmailDeliveryTests
{
    [Fact]
    public async Task UserCreatedIsPublishedToBothLocalQueueAndRabbitMq()
    {
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                services.AddOptions<EmailConfirmationOptions>();
                services.AddWolverine(options =>
                {
                    options.UseRabbitMq();
                    options.Publishes<UserCreated>();
                    options.Discovery.IncludeAssembly(typeof(ApiApplication).Assembly);
                    options.LocalQueue("user-created-confirmation").Sequential().UseDurableInbox();
                    options.PublishMessage<UserCreated>().ToLocalQueue("user-created-confirmation").UseDurableInbox();
                    options.StubAllExternalTransports();
                });
            })
            .Build();
        var cancellationToken = TestContext.Current.CancellationToken;
        await host.StartAsync(cancellationToken);

        var bus = host.Services.GetRequiredService<IMessageBus>();
        var message = new UserCreated(Guid.NewGuid(), DateTimeOffset.UtcNow, Guid.NewGuid());
        var destinations = bus.PreviewSubscriptions(message)
            .Select(subscription => subscription.Destination?.AbsoluteUri)
            .ToArray();
        Assert.Equal(2, destinations.Length);
        Assert.Contains("local://user-created-confirmation/", destinations);
        Assert.Contains(destinations, destination => destination is not null && destination.StartsWith("rabbitmq:", StringComparison.Ordinal));

        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public async Task WolverineRoutesConfirmationMessagesToLocalQueues()
    {
        using var host = Host.CreateDefaultBuilder()
            .ConfigureServices(services =>
            {
                services.AddOptions<EmailConfirmationOptions>();
                services.AddWolverine(options =>
                {
                    options.Discovery.IncludeAssembly(typeof(ApiApplication).Assembly);
                    options.LocalQueueFor<EmailConfirmationCreated>().Sequential().UseDurableInbox();
                    options.LocalQueueFor<SendConfirmationEmailCommand>().Sequential().UseDurableInbox();
                });
            })
            .Build();
        var cancellationToken = TestContext.Current.CancellationToken;
        await host.StartAsync(cancellationToken);

        var bus = host.Services.GetRequiredService<IMessageBus>();
        var identifier = Guid.NewGuid();
        var created = new EmailConfirmationCreated(Guid.NewGuid(), DateTimeOffset.UtcNow, identifier);
        var command = new SendConfirmationEmailCommand(identifier);
        Assert.StartsWith("local:", Assert.Single(bus.PreviewSubscriptions(created)).Destination?.AbsoluteUri, StringComparison.Ordinal);
        Assert.StartsWith("local:", Assert.Single(bus.PreviewSubscriptions(command)).Destination?.AbsoluteUri, StringComparison.Ordinal);

        await host.StopAsync(cancellationToken);
    }

    [Fact]
    public void DurableMessagesRoundTrip()
    {
        var identifier = Guid.NewGuid();
        var message = new SendConfirmationEmailCommand(identifier);
        var payload = JsonSerializer.SerializeToUtf8Bytes(message);
        var restored = JsonSerializer.Deserialize<SendConfirmationEmailCommand>(payload);

        Assert.NotNull(restored);
        Assert.Equal(identifier, restored.EmailConfirmationId);
        var created = new EmailConfirmationCreated(Guid.NewGuid(), DateTimeOffset.UtcNow, identifier);
        var restoredEvent = JsonSerializer.Deserialize<EmailConfirmationCreated>(JsonSerializer.Serialize(created));
        Assert.NotNull(restoredEvent);
        Assert.Equal(identifier, restoredEvent.EmailConfirmationId);
        var confirmed = new EmailConfirmed(Guid.NewGuid(), DateTimeOffset.UtcNow, identifier, "user@example.test");
        Assert.Equal(confirmed, JsonSerializer.Deserialize<EmailConfirmed>(JsonSerializer.Serialize(confirmed)));
    }

    [Theory]
    [InlineData("disabled")]
    [InlineData("invalid")]
    [InlineData("missing")]
    [InlineData("expired")]
    [InlineData("confirmed")]
    public async Task UndeliverableMessageDoesNotResolveProvider(string scenario)
    {
        var identifier = EmailConfirmationId.Create(Guid.NewGuid());
        var clock = new FixedClock();
        var (user, confirmation) = CreateConfirmation(identifier, clock, expired: scenario == "expired");
        if (scenario == "confirmed")
        {
            Assert.True(confirmation.TryConfirm(user, clock.UtcNow));
        }

        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IClock>(clock)
            .AddSingleton<IOptions<EmailConfirmationOptions>>(
                new OptionsWrapper<EmailConfirmationOptions>(new EmailConfirmationOptions
                {
                    IsEnabled = scenario != "disabled",
                    LifetimeInHours = 24,
                    TemplateName = "confirmation",
                }))
            .AddSingleton<IEmailConfirmationCommandRepository>(new ConfirmationRepository(scenario == "missing" ? null : confirmation))
            .AddSingleton<Func<IConfirmationEmailSender>>(() => throw new InvalidOperationException("The email sender must not be resolved."))
            .BuildServiceProvider();

        var message = new SendConfirmationEmailCommand(scenario == "invalid" ? Guid.Empty : identifier.Value);
        var handler = ActivatorUtilities.CreateInstance<SendConfirmationEmailCommandHandler>(services);
        if (scenario == "invalid")
        {
            await Assert.ThrowsAsync<InvalidValueObjectValueException>(() =>
                handler.HandleAsync(message, TestContext.Current.CancellationToken));
        }
        else
        {
            await handler.HandleAsync(message, TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(false, null, null, true)]
    [InlineData(true, null, "confirmation", false)]
    [InlineData(true, "test-key", null, false)]
    [InlineData(true, "test-key", "confirmation", true)]
    public void ConfirmationOptionsRequireTemplateAndTokenOnlyWhenEnabled(
        bool enabled, string? apiToken, string? templateId, bool valid)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["EmailConfirmation:Enabled"] = enabled.ToString(),
            ["EmailConfirmation:TemplateId"] = templateId,
            ["EmailConfirmation:PublicWebBaseUrl"] = "https://example.test",
            ["ResendOptions:ApiToken"] = apiToken,
            ["JwtOptions:Issuer"] = "test",
            ["JwtOptions:Audience"] = "test",
            ["JwtOptions:SigningKey"] = "test-signing-key",
            ["GrpcOptions:BeatportTokenProvider:Address"] = "http://localhost:5000",
            ["GrpcOptions:RssFeedDocumentGrpcClient:Address"] = "http://localhost:5001",
            ["RabbitMQOptions:HostName"] = "localhost",
            ["RabbitMQOptions:Port"] = "5672",
            ["RabbitMQOptions:UserName"] = "test",
            ["RabbitMQOptions:Password"] = "test",
            ["RabbitMQOptions:VirtualHost"] = "/",
            ["ConnectionStrings:ApiDbContext"] = "Host=localhost;Database=test;Username=test;Password=test",
        }).Build();
        using var services = new ServiceCollection()
            .AddLogging()
            .AddInfrastructure(configuration)
            .BuildServiceProvider();
        var options = services.GetRequiredService<IOptions<DeliveryConfirmationOptions>>();

        if (valid)
        {
            Assert.Equal(enabled, options.Value.Enabled);
            Assert.NotNull(services.GetRequiredService<Func<IConfirmationEmailSender>>());
            Assert.NotNull(services.GetRequiredService<ITransactionFactory>());
        }
        else
        {
            Assert.Throws<OptionsValidationException>(() => options.Value);
        }
    }

    [Fact]
    public async Task LegacyDeliveryRejectsMessagesWhenDisabled()
    {
        var (_, confirmation) = CreateConfirmation(EmailConfirmationId.Create(Guid.NewGuid()), new FixedClock());
        using var transport = new FakeResendTransport(HttpStatusCode.OK, """{"id":"c3dcb630-9e41-4f90-bccc-87267425c12e"}""");
        using var services = CreateSenderServices(transport, enabled: false);
        var sender = services.GetRequiredService<ResendConfirmationEmail>();

        await Assert.ThrowsAsync<PermanentConfirmationEmailException>(() =>
            sender.SendAsync(confirmation, TestContext.Current.CancellationToken));
        Assert.Empty(transport.Keys);
    }

    [Fact]
    public async Task SdkRequestUsesTemplateVariablesAndStableIdempotencyKey()
    {
        var identifier = EmailConfirmationId.Create(Guid.NewGuid());
        var (_, confirmation) = CreateConfirmation(identifier, new FixedClock());
        using var transport = new FakeResendTransport(HttpStatusCode.OK, """{"id":"c3dcb630-9e41-4f90-bccc-87267425c12e"}""");
        using var services = CreateSenderServices(transport);
        var sender = services.GetRequiredService<ResendConfirmationEmail>();

        await sender.SendAsync(confirmation, TestContext.Current.CancellationToken);
        await sender.SendAsync(confirmation, TestContext.Current.CancellationToken);

        var expectedIdempotencyKey = $"email-confirmation/{confirmation.Id.Value:D}";
        Assert.Equal([expectedIdempotencyKey, expectedIdempotencyKey], transport.Keys);
        Assert.NotNull(transport.Body);
        using var payload = JsonDocument.Parse(transport.Body);
        var expectedLink = $"https://example.test/base/confirm-email?token={identifier}";
        Assert.Equal(confirmation.EmailAddress.Value, payload.RootElement.GetProperty("to")[0].GetString());
        var template = payload.RootElement.GetProperty("template");
        Assert.Equal("email-confirmation", template.GetProperty("id").GetString());
        var variables = template.GetProperty("variables");
        Assert.Equal(expectedLink, variables.GetProperty("CONFIRMATION_URL").GetString());
        Assert.Equal("2026-11-19 12:01:00 UTC", variables.GetProperty("EXPIRES_AT").GetString());
        Assert.Equal("0.05", variables.GetProperty("VALID_HOURS").GetString());
    }

    [Theory]
    [InlineData(429, "rate_limit_exceeded", true)]
    [InlineData(503, "internal_server_error", true)]
    [InlineData(409, "concurrent_idempotent_requests", true)]
    [InlineData(409, "invalid_idempotent_request", false)]
    [InlineData(422, "validation_error", false)]
    public async Task ProviderFailuresAreClassifiedAndDoNotExposeResponseDetails(int status, string errorName, bool retry)
    {
        var identifier = EmailConfirmationId.Create(Guid.NewGuid());
        var (_, confirmation) = CreateConfirmation(identifier, new FixedClock());
        using var transport = new FakeResendTransport(
            (HttpStatusCode)status, JsonSerializer.Serialize(new { statusCode = status, name = errorName, message = identifier.ToString() }));
        using var services = CreateSenderServices(transport);
        var sender = services.GetRequiredService<ResendConfirmationEmail>();
        var cancellationToken = TestContext.Current.CancellationToken;

        var expectedException = retry ? typeof(RetryableException) : typeof(PermanentConfirmationEmailException);
        var failure = await Assert.ThrowsAsync(expectedException, () => sender.SendAsync(confirmation, cancellationToken));
        Assert.Null(failure.InnerException);
        Assert.DoesNotContain(identifier.ToString(), failure.ToString(), StringComparison.Ordinal);
        Assert.Single(transport.Keys);
    }

    private static ServiceProvider CreateSenderServices(FakeResendTransport transport, bool enabled = true)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ResendOptions:ApiToken"] = "test-key-not-sent",
        }).Build();

        var services = new ServiceCollection();
        services.AddEmailClient(configuration);
        services.AddHttpClient<IResend, ResendClient>()
            .ConfigurePrimaryHttpMessageHandler(() => transport);
        return services
            .AddSingleton<IOptions<DeliveryConfirmationOptions>>(new OptionsWrapper<DeliveryConfirmationOptions>(new DeliveryConfirmationOptions
            {
                Enabled = enabled,
                TemplateId = "email-confirmation",
                PublicWebBaseUrl = new Uri("https://example.test/base"),
            }))
            .AddTransient<ResendConfirmationEmail>()
            .BuildServiceProvider();
    }

    private static (User, EmailConfirmation) CreateConfirmation(EmailConfirmationId identifier, FixedClock clock, bool expired = false)
    {
        var user = User.Create(
            UserId.Create(Guid.NewGuid()),
            clock.UtcNow.AddMinutes(-2),
            Common.Domain.Common.EmailAddress.Create("user@example.test"),
            PasswordHash.Create("unused-hash"),
            null,
            null,
            UserStatus.Pending,
            null);
        var expiresAt = clock.UtcNow.AddMinutes(expired ? -1 : 1);
        return (user, EmailConfirmation.Create(
            identifier,
            user.CreatedAt,
            user.Id,
            user.EmailAddress,
            expiresAt));
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);
        public DateOnly UtcToday => DateOnly.FromDateTime(UtcNow.UtcDateTime);
    }

    private sealed class ConfirmationRepository(EmailConfirmation? confirmation) : IEmailConfirmationCommandRepository
    {
        public Task<EmailConfirmation?> FindAsync(EmailConfirmationId id, CancellationToken cancellationToken = default) =>
            Task.FromResult(confirmation?.Id == id ? confirmation : null);

        public Task AddAsync(EmailConfirmation value, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<UserId?> FindUserIdAsync(EmailConfirmationId id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeResendTransport(HttpStatusCode status, string response) : HttpMessageHandler
    {
        public List<string> Keys { get; } = [];
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Keys.Add(Assert.Single(request.Headers.GetValues("Idempotency-Key")));
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(response, Encoding.UTF8, "application/json") };
        }
    }
}
