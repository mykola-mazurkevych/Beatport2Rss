using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Beatport2Rss.Common.DistributedLock.Redis;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddRedisDistributedLock()
        {
            services.TryAddSingleton<IDistributedLockProvider, RedisDistributedLockProvider>();
            return services;
        }
    }
}
