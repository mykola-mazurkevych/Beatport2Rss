using System.Collections.Concurrent;
using System.Net;
using System.Text;

using Asp.Versioning;

using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.EmailConfirmations;
using Beatport2Rss.Api.Constants;
using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Api.Endpoints.EmailConfirmations;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Miscellaneous.Interfaces;
using Beatport2Rss.Common.Telemetry;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

using Moq;

using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;

using Xunit;

namespace Beatport2Rss.Api.IntegrationTests.Endpoints.EmailConfirmations;

[Collection<TracePrivacyTestIsolation>]
public sealed class TracePrivacyTests
{
    private const string GenericEndpoint = "http://127.0.0.1:49270/otlp";
    private const string TraceEndpoint = "http://127.0.0.1:49271/custom/trace-export";
    private const string DefaultServiceName = "confirmation-trace-test";

    [Theory]
    [InlineData(HttpStatusCode.OK, GenericEndpoint, "http/protobuf", null, null, GenericEndpoint + "/v1/traces", null, DefaultServiceName, Label = "Generic HTTP endpoint with default service name")]
    [InlineData(HttpStatusCode.NotFound, null, null, TraceEndpoint, "http/protobuf", TraceEndpoint, "", DefaultServiceName, Label = "Trace endpoint only with empty service name")]
    [InlineData(HttpStatusCode.NotFound, GenericEndpoint, "grpc", TraceEndpoint, "http/protobuf", TraceEndpoint, "custom-api", "custom-api", Label = "Trace endpoint and protocol override generic settings")]
    [InlineData(HttpStatusCode.NotFound, GenericEndpoint, "grpc", null, "http/protobuf", GenericEndpoint + "/v1/traces", "  ", DefaultServiceName, Label = "Trace protocol override with generic endpoint")]
    public async Task ConfirmationTraceUsesTemplatesAndConfiguredOtlpDestination(
        HttpStatusCode expectedStatus,
        string? genericEndpoint,
        string? genericProtocol,
        string? tracesEndpoint,
        string? tracesProtocol,
        string expectedEndpoint,
        string? serviceNameOverride,
        string expectedServiceName)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var exports = new ConcurrentQueue<Export>();
        var confirmationId = EmailConfirmationId.Create(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var repository = new Mock<IEmailConfirmationQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.FindAsync(confirmationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(expectedStatus == HttpStatusCode.OK
                ? new EmailConfirmationReadModel(confirmationId, null, null, EmailAddress.Create("user@example.test"), now.AddHours(24), null)
                : null);
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(now);

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["EmailConfirmationOptions:LifetimeInHours"] = "24";
        builder.Configuration["EmailConfirmationOptions:From"] = "Beatport2Rss <no-reply@example.test>";
        builder.Configuration["EmailConfirmationOptions:Uri"] = "https://example.test/confirm-email";
        builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = genericEndpoint;
        builder.Configuration["OTEL_EXPORTER_OTLP_PROTOCOL"] = genericProtocol;
        builder.Configuration["OTEL_EXPORTER_OTLP_TRACES_ENDPOINT"] = tracesEndpoint;
        builder.Configuration["OTEL_EXPORTER_OTLP_TRACES_PROTOCOL"] = tracesProtocol;
        builder.Configuration["OTEL_SERVICE_NAME"] = serviceNameOverride;
        builder.Services.AddApplication(builder.Configuration);
        builder.Services.AddApiVersioning(options => options.ApiVersionReader = new HeaderApiVersionReader(RequestHeaderNames.ApiVersion));
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton(repository.Object);
        builder.Services.AddSingleton(clock.Object);
        builder.Services.Configure<OtlpExporterOptions>(options => options.HttpClientFactory = () => new HttpClient(new CaptureExportHandler(exports)));
        builder.Services.AddBeatportTracing(builder.Configuration, DefaultServiceName);
        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.SetSampler(new AlwaysOnSampler()));

        using var client = new HttpClient();
        client.DefaultRequestHeaders.Add(RequestHeaderNames.ApiVersion, "1.0");
        await using var app = builder.Build();
        app.BuildEmailConfirmationEndpoints(app.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).Build());
        app.MapGet("/health", () => Results.Ok());
        app.MapGet("/confirm-email/{id}", async (string id, CancellationToken requestCancellationToken) =>
        {
            using var apiResponse = await client.GetAsync(new Uri(client.BaseAddress!, $"/email-confirmations/{id}"), requestCancellationToken);
            return Results.StatusCode((int)apiResponse.StatusCode);
        });

        await app.StartAsync(cancellationToken);
        client.BaseAddress = new Uri(app.Urls.Single());

        const string querySecret = "confirmation-query-secret";
        using var response = await client.GetAsync(new Uri(client.BaseAddress, $"/confirm-email/{confirmationId}?q={querySecret}"), cancellationToken);
        Assert.Equal(expectedStatus, response.StatusCode);
        repository.Verify(value => value.FindAsync(confirmationId, It.IsAny<CancellationToken>()), Times.Once);
        using var healthResponse = await client.GetAsync(new Uri(client.BaseAddress, "/health"), cancellationToken);
        Assert.Equal(HttpStatusCode.OK, healthResponse.StatusCode);

        await app.StopAsync(cancellationToken);
        var provider = app.Services.GetRequiredService<TracerProvider>();
        Assert.True(provider.ForceFlush());
        Assert.NotEmpty(exports);
        var expectedUri = new Uri(expectedEndpoint);
        Assert.All(exports, export =>
        {
            Assert.Equal(expectedUri, export.Endpoint);
            Assert.Equal("application/x-protobuf", export.MediaType);
        });
        var exportedSpans = string.Concat(exports.Select(export => export.Payload));
        Assert.Contains(expectedServiceName, exportedSpans, StringComparison.Ordinal);
        Assert.Contains("GET /confirm-email/{id}", exportedSpans, StringComparison.Ordinal);
        Assert.Equal(3, exportedSpans.Split("GET /email-confirmations/{id}", StringSplitOptions.None).Length);
        Assert.DoesNotContain(confirmationId.ToString(), exportedSpans, StringComparison.Ordinal);
        Assert.DoesNotContain(querySecret, exportedSpans, StringComparison.Ordinal);
        Assert.DoesNotContain("/health", exportedSpans, StringComparison.Ordinal);
    }

    private sealed record Export(Uri? Endpoint, string? MediaType, string Payload);

    private sealed class CaptureExportHandler(ConcurrentQueue<Export> exports) : HttpMessageHandler
    {
        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var body = request.Content!.ReadAsStream(cancellationToken);
            using var reader = new StreamReader(body, Encoding.UTF8);
            exports.Enqueue(new Export(request.RequestUri, request.Content.Headers.ContentType?.MediaType, reader.ReadToEnd()));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(Send(request, cancellationToken));
    }
}
