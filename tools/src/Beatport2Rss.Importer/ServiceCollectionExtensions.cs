using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Importer;

internal static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection Configure() =>
            services
                .AddSingleton<IApplication, Application>();
    }
}