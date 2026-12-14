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
        var configuration = CreateConfiguration(lifetime, "Beatport2Rss <no-reply@example.test>");
        await using var provider = new ServiceCollection().AddApplication(configuration).BuildServiceProvider();

        await provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken);
        var options = provider.GetRequiredService<IOptions<EmailConfirmationOptions>>().Value;

        Assert.True(options.IsEnabled);
        Assert.Equal(expectedLifetime, options.LifetimeInHours);
        Assert.Equal("Beatport2Rss <no-reply@example.test>", options.From);
        Assert.Equal(new Uri("https://example.test/confirm-email"), options.Uri);
    }

    [Theory]
    [InlineData("23", "Beatport2Rss <no-reply@example.test>")]
    [InlineData("169", "Beatport2Rss <no-reply@example.test>")]
    [InlineData("24", " ")]
    public async Task AddApplication_ShouldRejectInvalidOptionsAtStartup(string lifetime, string from)
    {
        var configuration = CreateConfiguration(lifetime, from);
        await using var provider = new ServiceCollection().AddApplication(configuration).BuildServiceProvider();

        await Assert.ThrowsAsync<OptionsValidationException>(
            () => provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AddApplication_ShouldRequireOptionsSection()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddApplication(configuration));
    }

    [Theory]
    [InlineData("relative/path")]
    [InlineData("ftp://example.test")]
    [InlineData("https://example.test/?query=1")]
    [InlineData("https://example.test/#fragment")]
    [InlineData("https://user@example.test")]
    public async Task AddApplication_ShouldRejectInvalidConfirmationEmailUri(string value)
    {
        var configuration = CreateConfiguration("24", "sender@example.test", value);
        await using var provider = new ServiceCollection().AddApplication(configuration).BuildServiceProvider();

        await Assert.ThrowsAsync<OptionsValidationException>(
            () => provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken));
    }

    private static IConfiguration CreateConfiguration(string lifetime, string from, string confirmationPageUrl = "https://example.test/confirm-email") =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PersistentSessionOptions:IdleTimeoutInDays"] = "30",
                ["PersistentSessionOptions:AbsoluteLifetimeInDays"] = "90",
                ["EmailConfirmationOptions:IsEnabled"] = "true",
                ["EmailConfirmationOptions:LifetimeInHours"] = lifetime,
                ["EmailConfirmationOptions:From"] = from,
                ["EmailConfirmationOptions:Uri"] = confirmationPageUrl,
            })
            .Build();
}
