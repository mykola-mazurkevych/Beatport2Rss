using System.Security.Cryptography;

using Beatport2Rss.Common.Redis;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

using StackExchange.Redis;

namespace Beatport2Rss.Web.Sessions;

internal sealed partial class SessionRevocationQueue(
    IConnectionMultiplexer connection,
    IOptions<RedisOptions> redisOptions,
    IDataProtectionProvider dataProtection,
    IServiceScopeFactory scopeFactory,
    ILogger<SessionRevocationQueue> logger) : BackgroundService
{
    private readonly RedisKey _queue = redisOptions.Value.KeyPrefix + "session-revocations";
    private readonly IDataProtector _protector = dataProtection.CreateProtector(nameof(SessionRevocationQueue));
    private readonly SemaphoreSlim _gate = new(1);

    public Task EnqueueAsync(string key, AuthenticationTicket ticket) =>
        connection.GetDatabase().HashSetAsync(_queue, key, _protector.Protect(TicketSerializer.Default.Serialize(ticket)));

    public async Task ProcessAsync(string key, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var database = connection.GetDatabase();
            var value = await database.HashGetAsync(_queue, key);
            if (value.IsNull)
            {
                return;
            }

            AuthenticationTicket? ticket;
            try
            {
                ticket = TicketSerializer.Default.Deserialize(_protector.Unprotect((byte[])value!));
            }
            catch (CryptographicException)
            {
                LogUnreadableEntry();
                await database.HashDeleteAsync(_queue, key);
                return;
            }

            if (ticket is null || (ticket.Properties.IsPersistent && ticket.Properties.ExpiresUtc <= DateTimeOffset.UtcNow))
            {
                await database.HashDeleteAsync(_queue, key);
                return;
            }

            using var scope = scopeFactory.CreateScope();
            var client = scope.ServiceProvider.GetRequiredService<SessionClient>();
            var properties = ticket.Properties;
            var result = await client.DeleteAsync(properties.Items["access_token"]!, cancellationToken);
            if (result.IsRejected)
            {
                var refresh = await client.RefreshAsync(
                    properties.Items["access_token"]!, properties.Items["refresh_token"]!, properties.Items["rotation_id"]!, cancellationToken);
                if (refresh.Tokens is { } tokens)
                {
                    properties.Items["access_token"] = tokens.AccessToken;
                    properties.Items["refresh_token"] = tokens.RefreshToken;
                    properties.Items["rotation_id"] = Guid.NewGuid().ToString("D");
                    await EnqueueAsync(key, ticket);
                    result = await client.DeleteAsync(tokens.AccessToken, cancellationToken);
                }
                else
                {
                    result = refresh;
                }
            }

            if (!result.IsUnavailable)
            {
                await database.HashDeleteAsync(_queue, key);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public override void Dispose()
    {
        _gate.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await foreach (var entry in connection.GetDatabase().HashScanAsync(_queue).WithCancellation(stoppingToken))
                {
                    await ProcessAsync(entry.Name.ToString(), stoppingToken);
                }
            }
            catch (RedisException)
            {
                LogRetryUnavailable();
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A queued session revocation could not be decrypted.")]
    private partial void LogUnreadableEntry();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Session revocation retries could not access Redis.")]
    private partial void LogRetryUnavailable();
}
