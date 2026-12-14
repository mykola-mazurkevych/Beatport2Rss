using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Common.Redis;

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
            "ConnectRetry must be non-negative"
        ),
        (
            options => options.ConnectTimeoutMilliseconds > 0,
            "ConnectTimeoutMilliseconds must be positive"
        ),
        (
            options => options.SyncTimeoutMilliseconds > 0,
            "SyncTimeoutMilliseconds must be positive"
        ),
        (
            options => options.AsyncTimeoutMilliseconds > 0,
            "AsyncTimeoutMilliseconds must be positive"
        ),
        (
            options => !string.IsNullOrWhiteSpace(options.Password),
            "password should not be empty or whitespace"),
        (
            options =>
            {
                if (string.IsNullOrWhiteSpace(options.KeyPrefix))
                {
                    return false;
                }

                var parts = options.KeyPrefix.Split(':');
                return parts is [_, _, { Length: 0 }] &&
                       IsValidSegment(parts[0]) &&
                       IsValidSegment(parts[1]);

                static bool IsValidSegment(string segment) =>
                    segment.Length > 0 &&
                    segment.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
            },
            "RedisOptions:KeyPrefix must use the format environment:service: with letters, digits, hyphens, or underscores."),
    ];

    public required string Host { get; init; }

    public required int Port { get; init; }

    public required string? User { get; init; }

    public required string Password { get; init; }

    public required bool UseTls { get; init; }

    public required string KeyPrefix { get; init; }

    public int ConnectRetry { get; init; }

    public int ConnectTimeoutMilliseconds { get; init; } = 2000;

    public int SyncTimeoutMilliseconds { get; init; } = 2000;

    public int AsyncTimeoutMilliseconds { get; init; } = 2000;
}
