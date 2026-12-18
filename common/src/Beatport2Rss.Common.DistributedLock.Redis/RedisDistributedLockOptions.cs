using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Common.DistributedLock.Redis;

public sealed record RedisDistributedLockOptions :
    IBeatport2RssOptions<RedisDistributedLockOptions>
{
    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<RedisDistributedLockOptions, bool> Validate, string Reason)> Validations =>
    [
        (
            options =>
                options.AcquisitionTimeout >= TimeSpan.FromMilliseconds(1) &&
                options.AcquisitionTimeout <= TimeSpan.FromSeconds(10),
            "acquisition timeout must be between 1 millisecond and 10 seconds"
        ),
    ];

    public required TimeSpan AcquisitionTimeout { get; init; }
}
