using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Xunit;

namespace Beatport2Rss.Common.DistributedLock.Redis.UnitTests;

public sealed class RedisDistributedLockTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(999)]
    [InlineData(10001)]
    public async Task Ttl_outside_configured_range_is_rejected_before_using_the_connection(int ttlMilliseconds)
    {
        var options = Microsoft.Extensions.Options.Options.Create(new RedisDistributedLockOptions
        {
            AcquisitionTimeout = TimeSpan.FromSeconds(2),
            MinLeaseTtl = TimeSpan.FromSeconds(1),
            MaxLeaseTtl = TimeSpan.FromSeconds(10),
        });
        var provider = new RedisDistributedLockProvider(null!, options);
        var token = TestContext.Current.CancellationToken;
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>("leaseTtl", () =>
            provider.AcquireAsync("feed", DistributedLockScope.Shared, TimeSpan.FromMilliseconds(ttlMilliseconds), token));
    }

    [Theory]
    [InlineData("00:00:00.001", 1)]
    [InlineData("00:00:10", 10000)]
    public void Acquisition_timeout_uses_configuration(string configured, int expectedMilliseconds)
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration["RedisDistributedLockOptions:AcquisitionTimeout"] = configured;
        builder.Configuration["RedisDistributedLockOptions:MinLeaseTtl"] = "00:00:00.001";
        builder.Configuration["RedisDistributedLockOptions:MaxLeaseTtl"] = "00:05:00";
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

        builder.Configuration["RedisDistributedLockOptions:MinLeaseTtl"] = "00:00:00.001";
        builder.Configuration["RedisDistributedLockOptions:MaxLeaseTtl"] = "00:05:00";
        builder.Services.AddRedisDistributedLock(builder.Configuration);
        using var host = builder.Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(null, "00:05:00")]
    [InlineData("00:00:00.001", null)]
    [InlineData("00:00:02", "00:00:01")]
    [InlineData("00:00:00.0011", "00:00:01")]
    [InlineData("00:00:00.001", "00:00:00.0019")]
    [InlineData("00:00:00.001", "25.00:00:00")]
    public async Task Missing_or_invalid_lease_ttl_bounds_fail_at_startup(string? min, string? max)
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration["RedisDistributedLockOptions:AcquisitionTimeout"] = "00:00:02";
        if (min is not null)
        {
            builder.Configuration["RedisDistributedLockOptions:MinLeaseTtl"] = min;
        }

        if (max is not null)
        {
            builder.Configuration["RedisDistributedLockOptions:MaxLeaseTtl"] = max;
        }

        builder.Services.AddRedisDistributedLock(builder.Configuration);
        using var host = builder.Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }
}
