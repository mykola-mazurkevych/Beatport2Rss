using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Xunit;

namespace Beatport2Rss.Common.DistributedLock.Redis.UnitTests;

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
        var provider = new RedisDistributedLockProvider(null!, null!, null!);
        var token = TestContext.Current.CancellationToken;
        var valid = TimeSpan.FromSeconds(1);
        await Assert.ThrowsAsync<ArgumentException>("resourceKey", () =>
            provider.AcquireAsync(" ", DistributedLockScope.Shared, valid, token));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>("leaseTtl", () =>
            provider.AcquireAsync("feed", DistributedLockScope.Shared, TimeSpan.Zero, token));
        Assert.Throws<ArgumentOutOfRangeException>("scope", () =>
            RedisDistributedLockProvider.BuildKey("test:api:", (DistributedLockScope)42, "feed"));
    }

    [Theory]
    [InlineData(null, 2000)]
    [InlineData("00:00:00.250", 250)]
    public void Acquisition_timeout_uses_configuration_or_the_default(string? configured, int expectedMilliseconds)
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        if (configured is not null)
        {
            builder.Configuration["RedisDistributedLockOptions:AcquisitionTimeout"] = configured;
        }

        builder.Services.AddRedisDistributedLock();
        using var host = builder.Build();

        var options = host.Services.GetRequiredService<IOptions<RedisDistributedLockOptions>>().Value;
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMilliseconds), options.AcquisitionTimeout);
    }

    [Fact]
    public async Task Invalid_acquisition_timeout_fails_at_startup()
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration["RedisDistributedLockOptions:AcquisitionTimeout"] = "00:00:00";
        builder.Services.AddRedisDistributedLock();
        using var host = builder.Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }
}
