using Beatport2Rss.Common.Cache.Redis.HealthChecks;
using Beatport2Rss.Common.Cache.Redis.Options;
using Beatport2Rss.Common.Options;

using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using StackExchange.Redis;

namespace Beatport2Rss.Common.Cache.Redis;

public static class ServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddRedisCache(IConfiguration configuration) =>
            services
                .ConfigureOptions(configuration)
                .AddRedisCache()
                .WithHealthChecks();

        private IServiceCollection AddRedisCache()
        {
            services
                .AddStackExchangeRedisCache(_ => { })
                .TryAddSingleton<IConnectionMultiplexer>(provider =>
                {
                    var options = provider.GetRequiredService<IOptions<RedisOptions>>().Value;
                    var connection = new ConfigurationOptions
                    {
                        EndPoints = { { options.Host, options.Port } },
                        User = options.User,
                        Password = options.Password,
                        Ssl = options.UseTls,
                        AbortOnConnectFail = false,
                        BacklogPolicy = BacklogPolicy.FailFast,
                        ConnectRetry = options.ConnectRetry,
                        ConnectTimeout = options.ConnectTimeoutInMilliseconds,
                        SyncTimeout = options.SyncTimeoutInMilliseconds,
                        AsyncTimeout = options.AsyncTimeoutInMilliseconds,
                    };

                    return ConnectionMultiplexer.Connect(connection);
                });

            return services;
        }

        private IServiceCollection ConfigureOptions(IConfiguration configuration)
        {
            services
                .ConfigureBeatport2RssOptions<RedisOptions>(configuration)
                .AddOptions<RedisCacheOptions>()
                .Configure<IOptions<RedisOptions>, IServiceProvider>((redisCacheOptions, redisOptions, serviceProvider) =>
                {
                    redisCacheOptions.InstanceName = redisOptions.Value.InstanceName;

                    // Keep UseForceReconnect disabled. RedisCache would dispose the shared multiplexer,
                    // and the factory would return that same disposed instance to the cache.
                    redisCacheOptions.ConnectionMultiplexerFactory = () => Task.FromResult(serviceProvider.GetRequiredService<IConnectionMultiplexer>());
                });

            return services;
        }

        private IServiceCollection WithHealthChecks()
        {
            services
                .AddHealthChecks()
                .AddCheck<RedisHealthCheck>("redis", tags: ["ready"], timeout: TimeSpan.FromSeconds(5));

            return services;
        }
    }
}
