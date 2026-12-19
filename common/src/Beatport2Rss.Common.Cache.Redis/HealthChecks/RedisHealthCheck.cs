using Microsoft.Extensions.Diagnostics.HealthChecks;

using StackExchange.Redis;

namespace Beatport2Rss.Common.Cache.Redis.HealthChecks;

internal sealed class RedisHealthCheck(IConnectionMultiplexer connection) :
    IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await connection.GetDatabase().PingAsync().WaitAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is RedisException or RedisTimeoutException)
        {
            return HealthCheckResult.Unhealthy("Redis did not respond to an authenticated ping.");
        }
    }
}
