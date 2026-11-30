using Beatport2Rss.Common.Email;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Resend;

using Xunit;

namespace Beatport2Rss.Common.Email.UnitTests.Options;

public sealed class ResendOptionsTests
{
    [Fact]
    public async Task AddEmailClient_ShouldValidateAndConfigureToken()
    {
        var configuration = CreateConfiguration("test-token");
        using var provider = new ServiceCollection().AddEmailClient(configuration).BuildServiceProvider();

        await provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken);

        Assert.Equal("test-token", provider.GetRequiredService<IOptions<ResendClientOptions>>().Value.ApiToken);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public async Task AddEmailClient_ShouldRejectMissingOrBlankTokenAtStartup(string? token)
    {
        var configuration = CreateConfiguration(token);
        using var provider = new ServiceCollection().AddEmailClient(configuration).BuildServiceProvider();

        await Assert.ThrowsAsync<OptionsValidationException>(
            () => provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void AddEmailClient_ShouldRequireResendSection()
    {
        var configuration = new ConfigurationBuilder().Build();

        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddEmailClient(configuration));
    }

    private static IConfiguration CreateConfiguration(string? token)
    {
        var values = new Dictionary<string, string?> { ["ResendOptions:Other"] = "value" };
        if (token is not null)
        {
            values["ResendOptions:ApiToken"] = token;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }
}
