using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Common.Redis;

public sealed class RedisOptions : IBeatport2RssOptions<RedisOptions>
{
    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 6379;

    public string? User { get; set; }

    public string Password { get; set; } = string.Empty;

    public bool UseTls { get; set; }

    public string KeyPrefix { get; set; } = string.Empty;

    public static bool Validate(RedisOptions options) =>
        Uri.CheckHostName(options.Host) != UriHostNameType.Unknown
        && options.Port is > 0 and <= 65535
        && !string.IsNullOrWhiteSpace(options.Password)
        && IsValidKeyPrefix(options.KeyPrefix);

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
