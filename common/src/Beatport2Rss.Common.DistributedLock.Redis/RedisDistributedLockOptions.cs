using Beatport2Rss.Common.Options.Interfaces;

namespace Beatport2Rss.Common.DistributedLock.Redis;

public sealed record RedisDistributedLockOptions :
    IBeatport2RssOptions<RedisDistributedLockOptions>
{
    private const int MinAcquisitionTimeoutMilliseconds = 1;
    private const int MaxAcquisitionTimeoutSeconds = 10;

    private const int LeaseTtlFloorMilliseconds = 1;
    private const int LeaseTtlCeilingMilliseconds = int.MaxValue;

    public static bool ValidateOnStart => true;

    public static IEnumerable<(Func<RedisDistributedLockOptions, bool> Validate, string Reason)> Validations =>
    [
        (
            options =>
                options.AcquisitionTimeout >= TimeSpan.FromMilliseconds(MinAcquisitionTimeoutMilliseconds) &&
                options.AcquisitionTimeout <= TimeSpan.FromSeconds(MaxAcquisitionTimeoutSeconds),
            $"acquisition timeout must be between {MinAcquisitionTimeoutMilliseconds} millisecond and {MaxAcquisitionTimeoutSeconds} seconds"
        ),
        (
            options =>
                options.MinLeaseTtl >= TimeSpan.FromMilliseconds(LeaseTtlFloorMilliseconds) &&
                options.MinLeaseTtl.Ticks % TimeSpan.TicksPerMillisecond == 0,
            $"minimum lease TTL must be a whole number of milliseconds and at least {LeaseTtlFloorMilliseconds} millisecond"
        ),
        (
            options =>
                options.MaxLeaseTtl >= options.MinLeaseTtl &&
                options.MaxLeaseTtl <= TimeSpan.FromMilliseconds(LeaseTtlCeilingMilliseconds) &&
                options.MaxLeaseTtl.Ticks % TimeSpan.TicksPerMillisecond == 0,
            $"maximum lease TTL must be a whole number of milliseconds between the minimum lease TTL and {LeaseTtlCeilingMilliseconds} milliseconds"
        ),
    ];

    public required TimeSpan AcquisitionTimeout { get; init; }

    public required TimeSpan MinLeaseTtl { get; init; }

    public required TimeSpan MaxLeaseTtl { get; init; }
}
