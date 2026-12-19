using Beatport2Rss.Common.Cache.Redis;
using Beatport2Rss.Common.Cache.Redis.Options;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

using Xunit;

namespace Beatport2Rss.Common.Redis.UnitTests;

public sealed class RedisOptionsTests
{
    [Fact]
    public void Redis_configuration_section_is_required()
    {
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);

        var exception = Assert.Throws<InvalidOperationException>(
            () => builder.Services.AddRedisCache(builder.Configuration));

        Assert.Contains(nameof(RedisOptions), exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Host", "https://redis", "host must be a DNS name or IP address")]
    [InlineData("Port", null, "port must be between 1 and 65535")]
    [InlineData("Port", "65536", "port must be between 1 and 65535")]
    [InlineData(nameof(RedisOptions.ConnectRetry), "-1", "connect retry must be non-negative")]
    [InlineData(nameof(RedisOptions.ConnectTimeoutInMilliseconds), "0", "connect timeout in milliseconds must be positive")]
    [InlineData(nameof(RedisOptions.SyncTimeoutInMilliseconds), "-1", "sync timeout in milliseconds must be positive")]
    [InlineData(nameof(RedisOptions.AsyncTimeoutInMilliseconds), "0", "async timeout in milliseconds must be positive")]
    [InlineData("Password", "", "password should not be empty or whitespace")]
    [InlineData("InstanceName", null, "instance name cannot be empty")]
    [InlineData("InstanceName", " ", "instance name cannot be empty")]
    public async Task Invalid_configuration_fails_at_startup_with_reason(
        string field, string? invalidValue, string expectedReason)
    {
        const string password = "test-credential-must-not-appear";
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        var configuration = new Dictionary<string, string?>
        {
            ["RedisOptions:Host"] = "localhost",
            ["RedisOptions:Port"] = "6379",
            ["RedisOptions:Password"] = password,
            ["RedisOptions:InstanceName"] = "test:web:",
        };
        var key = $"RedisOptions:{field}";
        if (invalidValue is null)
        {
            configuration.Remove(key);
        }
        else
        {
            configuration[key] = invalidValue;
        }

        builder.Configuration.AddInMemoryCollection(configuration);
        builder.Services.AddRedisCache(builder.Configuration);
        using var host = builder.Build();

        var exception = await Assert.ThrowsAsync<OptionsValidationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains(expectedReason, Assert.Single(exception.Failures), StringComparison.Ordinal);
        Assert.DoesNotContain(password, exception.ToString(), StringComparison.Ordinal);
    }
}
