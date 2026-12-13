using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Common.Redis;

public sealed class RedisOptions : IBeatport2RssOptions<RedisOptions>
{
    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<RedisOptions, bool> validate, string failureMessage)> Validations =>
    [
        (options => Uri.CheckHostName(options.Host) != UriHostNameType.Unknown,
            "RedisOptions:Host must be a DNS name or IP address."),
        (options => options.Port is > 0 and <= 65535,
            "RedisOptions:Port must be between 1 and 65535."),
        (options => !string.IsNullOrWhiteSpace(options.Password),
            "RedisOptions:Password must be supplied by a secret provider."),
        (options => IsValidKeyPrefix(options.KeyPrefix),
            "RedisOptions:KeyPrefix must use the format environment:service: with letters, digits, hyphens, or underscores.")
    ];

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 6379;

    public string? User { get; set; }

    public string Password { get; set; } = string.Empty;

    public bool UseTls { get; set; }

    public string KeyPrefix { get; set; } = string.Empty;

    private static bool IsValidKeyPrefix(string? prefix)
    {
        if (prefix is null)
        {
            return false;
        }

        var parts = prefix.Split(':');
        return parts.Length == 3 && parts[2].Length == 0 && IsValidSegment(parts[0]) && IsValidSegment(parts[1]);
    }

    private static bool IsValidSegment(string segment)
        => segment.Length > 0 && segment.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_');
}
