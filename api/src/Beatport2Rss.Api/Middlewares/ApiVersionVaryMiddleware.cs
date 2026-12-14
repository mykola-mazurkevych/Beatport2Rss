using Asp.Versioning;

using Beatport2Rss.Api.Constants;

using Microsoft.Net.Http.Headers;

namespace Beatport2Rss.Api.Middlewares;

internal static class ApiVersionVaryMiddleware
{
    extension(IApplicationBuilder app)
    {
        public IApplicationBuilder UseApiVersionVaryMiddleware() =>
            app.Use(HandleAsync);

        private static async Task HandleAsync(HttpContext context, Func<Task> next)
        {
            context.Response.OnStarting(() =>
            {
                var endpoint = context.GetEndpoint();
                var metadata = endpoint?.Metadata.GetMetadata<ApiVersionMetadata>();

                // Routing and versioning rejection endpoints can lack the original endpoint metadata.
                if ((metadata is { IsApiVersionNeutral: false } ||
                     endpoint is not RouteEndpoint ||
                     context.Response.Headers.ContainsKey("api-supported-versions")) &&
                    !context.Response.Headers.GetCommaSeparatedValues(HeaderNames.Vary)
                        .Any(value => value == "*" || value.Equals(RequestHeaderNames.ApiVersion, StringComparison.OrdinalIgnoreCase)))
                {
                    context.Response.Headers.AppendCommaSeparatedValues(HeaderNames.Vary, RequestHeaderNames.ApiVersion);
                }

                return Task.CompletedTask;
            });

            await next();
        }
    }
}
