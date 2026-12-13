using Microsoft.Extensions.DependencyInjection;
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
    [InlineData("Host", "https://redis")]
    [InlineData("Port", "65536")]
    [InlineData("Password", "")]
    [InlineData("KeyPrefix", null)]
    [InlineData("KeyPrefix", "web:")]
    public async Task Invalid_configuration_fails_at_startup_with_field_name(string field, string? invalidValue)
    {
        const string password = "test-credential-must-not-appear";
        var builder = Host.CreateEmptyApplicationBuilder(settings: null);
        builder.Configuration["RedisOptions:Host"] = "localhost";
        builder.Configuration["RedisOptions:Password"] = password;
        builder.Configuration["RedisOptions:KeyPrefix"] = "test:web:";
        builder.Configuration[$"RedisOptions:{field}"] = invalidValue;
        builder.Services.AddBeatport2RssRedis(builder.Configuration);
        using var host = builder.Build();

        var exception = await Assert.ThrowsAsync<OptionsValidationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains($"RedisOptions:{field}", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(password, exception.ToString(), StringComparison.Ordinal);
    }
}
