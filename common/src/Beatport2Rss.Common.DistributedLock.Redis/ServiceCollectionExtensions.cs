using Beatport2Rss.Common.Options;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Beatport2Rss.Common.DistributedLock.Redis;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddRedisDistributedLock()
        {
            services.ConfigureBeatport2RssOptions<RedisDistributedLockOptions>();
            services.TryAddSingleton<IDistributedLockProvider, RedisDistributedLockProvider>();
            return services;
        }
    }
}
