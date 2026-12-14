using Beatport2Rss.Common.Scriban.Interfaces;
using Beatport2Rss.Common.Scriban.Services;

using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Common.Scriban;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddTemplateLoader() =>
            services.AddTransient<ITemplateLoader, TemplateLoader>();
    }
}
