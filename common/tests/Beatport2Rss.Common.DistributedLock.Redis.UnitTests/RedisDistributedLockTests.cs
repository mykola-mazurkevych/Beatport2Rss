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
    [InlineData("00:00:00.001", 1)]
    [InlineData("00:00:10", 10000)]
    public void Acquisition_timeout_uses_configuration(string configured, int expectedMilliseconds)
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration["RedisDistributedLockOptions:AcquisitionTimeout"] = configured;
        builder.Services.AddRedisDistributedLock(builder.Configuration);
        using var host = builder.Build();

        var options = host.Services.GetRequiredService<IOptions<RedisDistributedLockOptions>>().Value;
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMilliseconds), options.AcquisitionTimeout);
    }

    [Fact]
    public void Lock_options_section_is_required()
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);

        Assert.Throws<InvalidOperationException>(() =>
            builder.Services.AddRedisDistributedLock(builder.Configuration));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("00:00:00")]
    [InlineData("00:00:10.001")]
    public async Task Missing_or_invalid_acquisition_timeout_fails_at_startup(string? configured)
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration["RedisDistributedLockOptions:Unrelated"] = "value";
        if (configured is not null)
        {
            builder.Configuration["RedisDistributedLockOptions:AcquisitionTimeout"] = configured;
        }

        builder.Services.AddRedisDistributedLock(builder.Configuration);
        using var host = builder.Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }
}
