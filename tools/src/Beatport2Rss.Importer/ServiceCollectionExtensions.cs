using Beatport2Rss.Importer.Importers;
using Beatport2Rss.Importer.Interfaces;

using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Importer;

internal static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection Configure() =>
            services
                .AddTransient<IImporter, FeedImporter>()
                ////.AddTransient<IImporter, FeedSubscriptionImporter>()
                ////.AddTransient<IImporter, SubscriptionImporter>()
                ////.AddTransient<IImporter, SubscriptionTagImporter>()
                .AddTransient<IImporter, TagImporter>()
                .AddSingleton<IApplication, Application>();
    }
}