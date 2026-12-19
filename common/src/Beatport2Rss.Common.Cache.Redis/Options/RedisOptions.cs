using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Common.Cache.Redis.Options;

public sealed record RedisOptions :
    IBeatport2RssOptions<RedisOptions>
{
    private const int MinPort = 1;
    private const int MaxPort = 65535;

    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<RedisOptions, bool> Validate, string Reason)> Validations =>
    [
        (
            options => Uri.CheckHostName(options.Host) != UriHostNameType.Unknown,
            "host must be a DNS name or IP address"
        ),
        (
            options => options.Port is >= MinPort and <= MaxPort,
            $"port must be between {MinPort} and {MaxPort}"
        ),
        (
            options => options.ConnectRetry >= 0,
            "connect retry must be non-negative"
        ),
        (
            options => options.ConnectTimeoutInMilliseconds > 0,
            "connect timeout in milliseconds must be positive"
        ),
        (
            options => options.SyncTimeoutInMilliseconds > 0,
            "sync timeout in milliseconds must be positive"
        ),
        (
            options => options.AsyncTimeoutInMilliseconds > 0,
            "async timeout in milliseconds must be positive"
        ),
        (
            options => !string.IsNullOrWhiteSpace(options.Password),
            "password should not be empty or whitespace"
        ),
        (
            options => !string.IsNullOrWhiteSpace(options.InstanceName),
            "instance name cannot be empty"
        ),
    ];

    public required string Host { get; init; }

    public required int Port { get; init; }

    public required string? User { get; init; }

    public required string Password { get; init; }

    public required bool UseTls { get; init; }

    public required string InstanceName { get; init; }

    public int ConnectRetry { get; init; }

    public int ConnectTimeoutInMilliseconds { get; init; } = 2000;

    public int SyncTimeoutInMilliseconds { get; init; } = 2000;

    public int AsyncTimeoutInMilliseconds { get; init; } = 2000;
}
