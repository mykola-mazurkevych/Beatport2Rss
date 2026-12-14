using Asp.Versioning;

using Beatport2Rss.Api.Constants;

namespace Beatport2Rss.Api;

internal static class ApiVersioningConfiguration
{
    public static void Configure(ApiVersioningOptions options)
    {
        options.DefaultApiVersion = ApiVersionsContainer.Default;
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
        options.ApiVersionReader = new HeaderApiVersionReader(RequestHeaderNames.ApiVersion);
    }
}
