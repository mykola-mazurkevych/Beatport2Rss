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
using Beatport2Rss.Common.Telemetry.Extensions;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.DependencyInjection;

using Moq;

using OpenTelemetry.Exporter;
using OpenTelemetry.Trace;

using Xunit;

namespace Beatport2Rss.Api.IntegrationTests.Endpoints.EmailConfirmations;

[Collection<TracePrivacyTestIsolation>]
public sealed class TracePrivacyTests
{
    private const string GenericEndpointUrl = "http://127.0.0.1:49270/otlp";
    private const string TraceEndpointUrl = "http://127.0.0.1:49271/custom/trace-export";
    private const string ConfirmationApiClient = "confirmation-api";
    private const string DefaultServiceName = "confirmation-trace-test";

    public enum ExportScenario
    {
        GenericHttp,
        TracesOnly,
        TracesOverrideGeneric,
        TracesProtocolOverride,
    }

    [Theory]
    [InlineData(ExportScenario.GenericHttp)]
    [InlineData(ExportScenario.TracesOnly)]
    [InlineData(ExportScenario.TracesOverrideGeneric)]
    [InlineData(ExportScenario.TracesProtocolOverride)]
    public async Task ConfirmationTraceUsesTemplatesAndConfiguredOtlpDestination(ExportScenario scenario)
    {
        var settings = scenario switch
        {
            ExportScenario.GenericHttp => new ExportSettings
            {
                GenericEndpoint = GenericEndpointUrl,
                GenericProtocol = "http/protobuf",
                ExpectedEndpoint = GenericEndpointUrl + "/v1/traces",
                ExpectedStatus = HttpStatusCode.OK,
            },
            ExportScenario.TracesOnly => new ExportSettings
            {
                TracesEndpoint = TraceEndpointUrl,
                TracesProtocol = "http/protobuf",
                ExpectedEndpoint = TraceEndpointUrl,
                ServiceNameOverride = string.Empty,
            },
            ExportScenario.TracesOverrideGeneric => new ExportSettings
            {
                GenericEndpoint = GenericEndpointUrl,
                GenericProtocol = "grpc",
                TracesEndpoint = TraceEndpointUrl,
                TracesProtocol = "http/protobuf",
                ExpectedEndpoint = TraceEndpointUrl,
                ServiceNameOverride = "custom-api",
                ExpectedServiceName = "custom-api",
            },
            ExportScenario.TracesProtocolOverride => new ExportSettings
            {
                GenericEndpoint = GenericEndpointUrl,
                GenericProtocol = "grpc",
                TracesProtocol = "http/protobuf",
                ExpectedEndpoint = GenericEndpointUrl + "/v1/traces",
                ServiceNameOverride = "  ",
            },
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var cancellationToken = TestContext.Current.CancellationToken;
        var exports = new ConcurrentQueue<Export>();
        var confirmationId = EmailConfirmationId.Create(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;
        var repository = new Mock<IEmailConfirmationQueryRepository>(MockBehavior.Strict);
        repository.Setup(value => value.FindAsync(confirmationId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(settings.ExpectedStatus == HttpStatusCode.OK
                ? new EmailConfirmationReadModel(confirmationId, null, null, EmailAddress.Create("user@example.test"), now.AddHours(24), null)
                : null);
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(now);

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration["EmailConfirmationOptions:LifetimeInHours"] = "24";
        builder.Configuration["EmailConfirmationOptions:From"] = "Beatport2Rss <no-reply@example.test>";
        builder.Configuration["EmailConfirmationOptions:Uri"] = "https://example.test/confirm-email";
        builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"] = settings.GenericEndpoint;
        builder.Configuration["OTEL_EXPORTER_OTLP_PROTOCOL"] = settings.GenericProtocol;
        builder.Configuration["OTEL_EXPORTER_OTLP_TRACES_ENDPOINT"] = settings.TracesEndpoint;
        builder.Configuration["OTEL_EXPORTER_OTLP_TRACES_PROTOCOL"] = settings.TracesProtocol;
        builder.Configuration["OTEL_SERVICE_NAME"] = settings.ServiceNameOverride;
        builder.Services.AddApplication(builder.Configuration);
        builder.Services.AddApiVersioning(options => options.ApiVersionReader = new HeaderApiVersionReader(RequestHeaderNames.ApiVersion));
        builder.Services.AddAuthorization();
        builder.Services.AddHttpClient(ConfirmationApiClient, client => client.DefaultRequestHeaders.Add(RequestHeaderNames.ApiVersion, "1.0"));
        builder.Services.AddSingleton(repository.Object);
        builder.Services.AddSingleton(clock.Object);
        builder.Services.Configure<OtlpExporterOptions>(options => options.HttpClientFactory = () => new HttpClient(new CaptureExportHandler(exports)));
        builder.Services.AddBeatportTracing(builder.Configuration, DefaultServiceName);
        builder.Services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.SetSampler(new AlwaysOnSampler()));

        await using var app = builder.Build();
        app.UsePathBase("/gateway");
        app.UseRouting();
        app.BuildEmailConfirmationEndpoints(app.NewApiVersionSet().HasApiVersion(new ApiVersion(1)).Build());
        app.MapGet("/health", () => Results.Ok());
        app.MapGet("/confirm-email/{id}", async (string id, HttpRequest request, IHttpClientFactory clients, CancellationToken requestCancellationToken) =>
        {
            using var apiClient = clients.CreateClient(ConfirmationApiClient);
            var apiUrl = UriHelper.BuildAbsolute(request.Scheme, request.Host, path: $"/gateway/email-confirmations/{id}");
            using var apiRequest = new HttpRequestMessage(HttpMethod.Get, new Uri(apiUrl));
            apiRequest.MarkAsEmailConfirmationRequest();
            using var apiResponse = await apiClient.SendAsync(apiRequest, requestCancellationToken);
            return Results.StatusCode((int)apiResponse.StatusCode);
        });

        await app.StartAsync(cancellationToken);
        using var client = new HttpClient();
        client.BaseAddress = new Uri(app.Urls.Single());

        const string querySecret = "confirmation-query-secret";
        using var response = await client.GetAsync(new Uri(client.BaseAddress, $"/confirm-email/{confirmationId}?q={querySecret}"), cancellationToken);
        Assert.Equal(settings.ExpectedStatus, response.StatusCode);
        repository.Verify(value => value.FindAsync(confirmationId, It.IsAny<CancellationToken>()), Times.Once);
        using var healthResponse = await client.GetAsync(new Uri(client.BaseAddress, "/health"), cancellationToken);
        Assert.Equal(HttpStatusCode.OK, healthResponse.StatusCode);

        await app.StopAsync(cancellationToken);
        var provider = app.Services.GetRequiredService<TracerProvider>();
        Assert.True(provider.ForceFlush());
        Assert.NotEmpty(exports);
        var expectedUri = new Uri(settings.ExpectedEndpoint);
        Assert.All(exports, export =>
        {
            Assert.Equal(expectedUri, export.Endpoint);
            Assert.Equal("application/x-protobuf", export.MediaType);
        });
        var exportedSpans = string.Concat(exports.Select(export => export.Payload));
        Assert.Contains(settings.ExpectedServiceName, exportedSpans, StringComparison.Ordinal);
        Assert.Contains("GET /confirm-email/{id}", exportedSpans, StringComparison.Ordinal);
        Assert.Equal(3, exportedSpans.Split("GET /email-confirmations/{id}").Length);
        Assert.DoesNotContain(confirmationId.ToString(), exportedSpans, StringComparison.Ordinal);
        Assert.DoesNotContain(querySecret, exportedSpans, StringComparison.Ordinal);
        Assert.DoesNotContain("/gateway", exportedSpans, StringComparison.Ordinal);
        Assert.DoesNotContain("/health", exportedSpans, StringComparison.Ordinal);
    }

    private sealed record ExportSettings
    {
        public string? GenericEndpoint { get; init; }
        public string? GenericProtocol { get; init; }
        public string? TracesEndpoint { get; init; }
        public string? TracesProtocol { get; init; }
        public string? ServiceNameOverride { get; init; }
        public required string ExpectedEndpoint { get; init; }
        public string ExpectedServiceName { get; init; } = DefaultServiceName;
        public HttpStatusCode ExpectedStatus { get; init; } = HttpStatusCode.NotFound;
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
