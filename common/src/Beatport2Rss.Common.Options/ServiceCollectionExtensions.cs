#pragma warning disable CA1034 // Nested types should not be visible

using Beatport2Rss.Common.Options.Interfaces;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Common.Options;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection ConfigureBeatport2RssOptions<TBeatport2RssOptions>(
            IConfiguration configuration,
            string? failureMessage = null)
            where TBeatport2RssOptions : class, IBeatport2RssOptions<TBeatport2RssOptions>
        {
            var optionsTypeName = typeof(TBeatport2RssOptions).Name;
            services
                .AddOptions<TBeatport2RssOptions>()
                .Configure(configuration.GetRequiredSection(key: optionsTypeName).Bind)
                .Validate(TBeatport2RssOptions.Validate, failureMessage ?? $"{optionsTypeName} is not valid")
                .ValidateOnStart();

            return services;
        }
    }
}