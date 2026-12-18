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
                options.AcquisitionTimeout <= TimeSpan.FromMilliseconds(int.MaxValue),
            "acquisition timeout must be between 1 and 2147483647 milliseconds"
        ),
    ];

    public TimeSpan AcquisitionTimeout { get; init; } = TimeSpan.FromSeconds(2);
}
