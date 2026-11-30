using Beatport2Rss.Api.Application.Options;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.Options;

public sealed class EmailConfirmationOptionsTests
{
    [Theory]
    [InlineData("24", 24)]
    [InlineData("168", 168)]
    public async Task AddApplication_ShouldBindAndValidateOptionsAtStartup(string lifetime, int expectedLifetime)
    {
        var configuration = CreateConfiguration(lifetime, "confirmation");
        using var provider = new ServiceCollection().AddApplication(configuration).BuildServiceProvider();

        await provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken);
        var options = provider.GetRequiredService<IOptions<EmailConfirmationOptions>>().Value;

        Assert.True(options.IsEnabled);
        Assert.Equal(expectedLifetime, options.LifetimeInHours);
        Assert.Equal("confirmation", options.TemplateName);
    }

    [Theory]
    [InlineData("23", "confirmation")]
    [InlineData("169", "confirmation")]
    [InlineData("24", " ")]
    public async Task AddApplication_ShouldRejectInvalidOptionsAtStartup(string lifetime, string template)
    {
        var configuration = CreateConfiguration(lifetime, template);
        using var provider = new ServiceCollection().AddApplication(configuration).BuildServiceProvider();

        await Assert.ThrowsAsync<OptionsValidationException>(
            () => provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AddApplication_ShouldRequireOptionsSection()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddApplication(configuration));
    }

    private static IConfiguration CreateConfiguration(string lifetime, string template) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["EmailConfirmationOptions:IsEnabled"] = "true",
                ["EmailConfirmationOptions:LifetimeInHours"] = lifetime,
                ["EmailConfirmationOptions:TemplateName"] = template,
            })
            .Build();
}
