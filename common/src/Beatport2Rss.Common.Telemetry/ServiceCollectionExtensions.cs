using Beatport2Rss.Common.Telemetry.Extensions;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using OpenTelemetry.Exporter;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace Beatport2Rss.Common.Telemetry;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddBeatportBackendTracing(IConfiguration configuration, string serviceName) =>
            services.AddBeatportTracing(configuration, serviceName, "Wolverine", "Quartz");

        public IServiceCollection AddBeatportTracing(IConfiguration configuration, string serviceName, params string[] activitySources)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);

            var tracesEndpoint = configuration["OTEL_EXPORTER_OTLP_TRACES_ENDPOINT"];
            if (string.IsNullOrWhiteSpace(tracesEndpoint) && string.IsNullOrWhiteSpace(configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
            {
                return services;
            }

            var serviceNameOverride = configuration["OTEL_SERVICE_NAME"];
            var effectiveServiceName = string.IsNullOrWhiteSpace(serviceNameOverride) ? serviceName : serviceNameOverride;
            services.AddOpenTelemetry()
                .ConfigureResource(resource => resource.AddService(effectiveServiceName))
                .WithTracing(tracing => tracing
                    .AddSource(activitySources)
                    .AddAspNetCoreInstrumentation(options =>
                    {
                        options.Filter = context => !context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase);
                        options.EnrichWithHttpRequest = (activity, request) => TracePrivacyProcessor.SetConfirmationRoute(activity, request.Path);
                    })
                    .AddHttpClientInstrumentation(options =>
                        options.EnrichWithHttpRequestMessage = (activity, request) =>
                        {
                            if (request.Options.TryGetValue(HttpRequestMessageExtensions.EmailConfirmationRequest, out var isConfirmation) && isConfirmation)
                            {
                                TracePrivacyProcessor.SetEmailConfirmationRoute(activity);
                            }
                            else if (request.RequestUri is { IsAbsoluteUri: true } uri)
                            {
                                TracePrivacyProcessor.SetConfirmationRoute(activity, PathString.FromUriComponent(uri));
                            }
                        })
                    .AddProcessor(new TracePrivacyProcessor())
                    .AddOtlpExporter(options =>
                    {
                        // AddOtlpExporter binds the generic OTLP settings only.
                        if (!string.IsNullOrWhiteSpace(tracesEndpoint))
                        {
                            options.Endpoint = new Uri(tracesEndpoint, UriKind.Absolute);
                        }

                        options.Protocol = configuration["OTEL_EXPORTER_OTLP_TRACES_PROTOCOL"]?.Trim().ToUpperInvariant() switch
                        {
                            null or "" => options.Protocol,
                            "GRPC" => OtlpExportProtocol.Grpc,
                            "HTTP/PROTOBUF" => OtlpExportProtocol.HttpProtobuf,
                            _ => throw new InvalidOperationException("OTEL_EXPORTER_OTLP_TRACES_PROTOCOL must be grpc or http/protobuf."),
                        };
                    }));

            return services;
        }
    }
}
