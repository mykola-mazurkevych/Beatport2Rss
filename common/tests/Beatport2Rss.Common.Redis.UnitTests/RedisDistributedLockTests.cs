using Beatport2Rss.Common.DistributedLock;
using Beatport2Rss.Common.DistributedLock.Redis;

using Xunit;

namespace Beatport2Rss.Common.Redis.UnitTests;

public sealed class RedisDistributedLockTests
{
    [Theory]
    [InlineData("test:api:", DistributedLockScope.Service, ":lock:test:service:api:feed:42")]
    [InlineData("test:builder:", DistributedLockScope.Service, ":lock:test:service:builder:feed:42")]
    [InlineData("test:api:", DistributedLockScope.Shared, ":lock:test:shared:feed:42")]
    [InlineData("test:builder:", DistributedLockScope.Shared, ":lock:test:shared:feed:42")]
    [InlineData("production:api:", DistributedLockScope.Shared, ":lock:production:shared:feed:42")]
    public void Resource_keys_follow_the_environment_and_scope(
        string prefix, DistributedLockScope scope, string expected)
    {
        var actual = RedisDistributedLockProvider.BuildKey(prefix, scope, "feed:42");
        Assert.Equal(expected, actual.ToString());
    }

    [Fact]
    public async Task Invalid_input_is_rejected_before_using_the_connection()
    {
        var provider = new RedisDistributedLockProvider(null!, null!);
        var token = TestContext.Current.CancellationToken;
        var valid = TimeSpan.FromSeconds(1);
        await Assert.ThrowsAsync<ArgumentException>("resourceKey", () =>
            provider.TryAcquireAsync(" ", DistributedLockScope.Shared, valid, valid, token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>("acquisitionTimeout", () =>
            provider.TryAcquireAsync("feed", DistributedLockScope.Shared, TimeSpan.Zero, valid, token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>("leaseTtl", () =>
            provider.TryAcquireAsync("feed", DistributedLockScope.Shared, valid, TimeSpan.Zero, token));
        Assert.Throws<ArgumentOutOfRangeException>("scope", () =>
            RedisDistributedLockProvider.BuildKey("test:api:", (DistributedLockScope)42, "feed"));
    }
}
