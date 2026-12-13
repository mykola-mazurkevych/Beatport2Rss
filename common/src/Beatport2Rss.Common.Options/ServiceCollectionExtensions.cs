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
            var optionsTypeName = typeof(TBeatport2RssOptions).Name;

            var optionsBuilder = services
                .AddOptions<TBeatport2RssOptions>()
                .Configure(configuration.GetRequiredSection(key: optionsTypeName).Bind);

            foreach ((Func<TBeatport2RssOptions, bool> validation, string reason) in TBeatport2RssOptions.Validations)
            {
                optionsBuilder = optionsBuilder.Validate(validation, failureMessage: $"{optionsTypeName} is not valid: {reason}.");
            }

            if (TBeatport2RssOptions.ValidateOnStart)
            {
                optionsBuilder.ValidateOnStart();
            }

            return services;
        }
    }
}