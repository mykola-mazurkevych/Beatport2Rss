using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Beatport2Rss.Common.DistributedLock.Redis;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddRedisDistributedLock()
        {
            services.AddOptions<RedisDistributedLockOptions>()
                .BindConfiguration(nameof(RedisDistributedLockOptions))
                .Validate(
                    options => options.AcquisitionTimeout >= TimeSpan.FromMilliseconds(1) &&
                               options.AcquisitionTimeout <= TimeSpan.FromMilliseconds(int.MaxValue),
                    "AcquisitionTimeout must be between 1 and 2147483647 milliseconds.")
                .ValidateOnStart();
            services.TryAddSingleton<IDistributedLockProvider, RedisDistributedLockProvider>();
            return services;
        }
    }
}
