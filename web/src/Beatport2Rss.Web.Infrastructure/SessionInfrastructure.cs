using Beatport2Rss.Common.Cache.Redis;
using Beatport2Rss.Web.Application;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Beatport2Rss.Web.Infrastructure;

public static class SessionInfrastructure
{
    public static IHttpClientBuilder AddSessionInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddRedisCache(configuration);
        var protection = services.AddDataProtection().SetApplicationName("Beatport2Rss.Web");
        if (configuration["DataProtectionKeyPath"] is { Length: > 0 } keyPath)
        {
            protection.PersistKeysToFileSystem(new DirectoryInfo(keyPath));
        }

        services.AddSingleton<ISessionTicketStorage, ProtectedSessionTicketStorage>();
        services.AddSingleton<ISessionCoordinator, LocalSessionCoordinator>();
        return services.AddHttpClient<ISessionClient, SessionClient>().RemoveAllLoggers();
    }
}
