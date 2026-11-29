#pragma warning disable CA1034 // Nested types should not be visible

using Beatport2Rss.Common.Options.Interfaces;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Common.Options;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection ConfigureBeatport2RssOptions<TBeatport2RssOptions>(IConfiguration configuration)
            where TBeatport2RssOptions : class, IBeatport2RssOptions<TBeatport2RssOptions>
        {
            services
                .AddOptions<TBeatport2RssOptions>()
                .Configure(configuration.GetRequiredSection(typeof(TBeatport2RssOptions).Name).Bind)
                .Validate(TBeatport2RssOptions.Validate)
                .ValidateOnStart();

            return services;
        }
    }
}