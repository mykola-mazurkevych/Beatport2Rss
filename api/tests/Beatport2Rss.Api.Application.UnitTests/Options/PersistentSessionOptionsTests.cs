using Beatport2Rss.Api.Application.Options;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.Options;

public sealed class PersistentSessionOptionsTests
{
    [Theory]
    [InlineData(null, "90")]
    [InlineData("30", null)]
    [InlineData("0", "90")]
    [InlineData("30", "-1")]
    public async Task Startup_RejectsMissingOrNonPositiveLifetimes(string? idleTimeout, string? absoluteLifetime)
    {
        using var provider = new ServiceCollection()
            .AddApplication(CreateConfiguration(idleTimeout, absoluteLifetime))
            .BuildServiceProvider();

        var error = await Assert.ThrowsAsync<OptionsValidationException>(
            () => provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken));
        Assert.Equal(typeof(PersistentSessionOptions), error.OptionsType);
    }

    [Fact]
    public void AddApplication_RequiresPersistentSessionSection()
    {
        var configuration = CreateConfiguration(null, null);

        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddApplication(configuration));
        Assert.Contains(nameof(PersistentSessionOptions), error.Message, StringComparison.Ordinal);
    }

    private static IConfiguration CreateConfiguration(string? idleTimeout, string? absoluteLifetime)
    {
        var values = new Dictionary<string, string?>
        {
            ["EmailConfirmationOptions:IsEnabled"] = "true",
            ["EmailConfirmationOptions:LifetimeInHours"] = "24",
            ["EmailConfirmationOptions:From"] = "no-reply@example.test",
            ["EmailConfirmationOptions:Uri"] = "https://example.test/confirm-email",
        };
        if (idleTimeout is not null)
        {
            values["PersistentSessionOptions:IdleTimeoutInDays"] = idleTimeout;
        }

        if (absoluteLifetime is not null)
        {
            values["PersistentSessionOptions:AbsoluteLifetimeInDays"] = absoluteLifetime;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
