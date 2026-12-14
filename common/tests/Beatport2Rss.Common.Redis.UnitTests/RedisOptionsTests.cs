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
            () => builder.Services.AddBeatport2RssRedis(builder.Configuration));

        Assert.Contains(nameof(RedisOptions), exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Host", "https://redis", "host must be a DNS name or IP address")]
    [InlineData("Port", null, "port must be between 1 and 65535")]
    [InlineData("Port", "65536", "port must be between 1 and 65535")]
    [InlineData("ConnectRetry", "-1", "ConnectRetry must be non-negative")]
    [InlineData("ConnectTimeoutMilliseconds", "0", "ConnectTimeoutMilliseconds must be positive")]
    [InlineData("SyncTimeoutMilliseconds", "-1", "SyncTimeoutMilliseconds must be positive")]
    [InlineData("AsyncTimeoutMilliseconds", "0", "AsyncTimeoutMilliseconds must be positive")]
    [InlineData("Password", "", "password should not be empty or whitespace")]
    [InlineData("KeyPrefix", null, "KeyPrefix must use the format environment:service:")]
    [InlineData("KeyPrefix", "web:", "KeyPrefix must use the format environment:service:")]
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
            ["RedisOptions:KeyPrefix"] = "test:web:",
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
        builder.Services.AddBeatport2RssRedis(builder.Configuration);
        using var host = builder.Build();

        var exception = await Assert.ThrowsAsync<OptionsValidationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains(expectedReason, Assert.Single(exception.Failures), StringComparison.Ordinal);
        Assert.DoesNotContain(password, exception.ToString(), StringComparison.Ordinal);
    }
}
