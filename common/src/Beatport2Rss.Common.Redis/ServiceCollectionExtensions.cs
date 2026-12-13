using Beatport2Rss.Common.Options;

using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

using StackExchange.Redis;

namespace Beatport2Rss.Common.Redis;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddBeatport2RssRedis(this IServiceCollection services, IConfiguration configuration)
    {
        services.ConfigureBeatport2RssOptions<RedisOptions>(configuration,
            "Check RedisOptions:Host (DNS name or IP address), RedisOptions:Port (1–65535), "
            + "RedisOptions:Password (nonblank secret), and RedisOptions:KeyPrefix "
            + "(environment:service: with letters, digits, hyphens, or underscores).");

        services.TryAddSingleton<IConnectionMultiplexer>(provider =>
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
                ConnectRetry = 0,
                ConnectTimeout = 2000,
                SyncTimeout = 2000,
                AsyncTimeout = 2000
            };

            return ConnectionMultiplexer.Connect(connection);
        });

        services.AddStackExchangeRedisCache(_ => { });
        services.AddOptions<RedisCacheOptions>()
            .Configure<IOptions<RedisOptions>, IServiceProvider>((cache, options, provider) =>
            {
                cache.InstanceName = options.Value.KeyPrefix;
                cache.ConnectionMultiplexerFactory =
                    () => Task.FromResult(provider.GetRequiredService<IConnectionMultiplexer>());
            });

        services.AddHealthChecks()
            .AddCheck<RedisHealthCheck>("redis", tags: ["ready"], timeout: TimeSpan.FromSeconds(5));

        return services;
    }
}
