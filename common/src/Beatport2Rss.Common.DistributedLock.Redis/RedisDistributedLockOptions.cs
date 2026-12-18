using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Common.DistributedLock.Redis;

public sealed record RedisDistributedLockOptions :
    IBeatport2RssOptions<RedisDistributedLockOptions>
{
    private const int MinAcquisitionTimeoutMilliseconds = 1;
    private const int MaxAcquisitionTimeoutSeconds = 10;

    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<RedisDistributedLockOptions, bool> Validate, string Reason)> Validations =>
    [
        (
            options =>
                options.AcquisitionTimeout >= TimeSpan.FromMilliseconds(MinAcquisitionTimeoutMilliseconds) &&
                options.AcquisitionTimeout <= TimeSpan.FromSeconds(MaxAcquisitionTimeoutSeconds),
            $"acquisition timeout must be between {MinAcquisitionTimeoutMilliseconds} millisecond and {MaxAcquisitionTimeoutSeconds} seconds"
        ),
    ];

    public required TimeSpan AcquisitionTimeout { get; init; }
}
