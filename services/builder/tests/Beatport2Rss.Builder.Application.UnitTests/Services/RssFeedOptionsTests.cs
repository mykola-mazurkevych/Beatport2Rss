using Beatport2Rss.Builder.Infrastructure.Options;
using Beatport2Rss.Common.Options;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using Xunit;

namespace Beatport2Rss.Builder.Application.UnitTests.Services;

public sealed class RssFeedOptionsTests
{
    [Theory]
    [InlineData("https://example.com/", true)]
    [InlineData("http://localhost:8081/", true)]
    [InlineData("/relative", false)]
    [InlineData("ftp://example.com/", false)]
    [InlineData(null, false)]
    public async Task StartupValidation_ShouldRequireAbsoluteHttpWebsite(string? website, bool valid)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RssFeedOptions:Website"] = website,
        }).Build();
        var services = new ServiceCollection();
        services.ConfigureBeatport2RssOptions<RssFeedOptions>(configuration);
        await using var provider = services.BuildServiceProvider();
        var validator = provider.GetRequiredService<IAsyncStartupValidator>();
        var cancellationToken = TestContext.Current.CancellationToken;

        if (valid)
        {
            await validator.ValidateAsync(cancellationToken);
            Assert.Equal(new Uri(website!), provider.GetRequiredService<IOptions<RssFeedOptions>>().Value.Website);
        }
        else
        {
            await Assert.ThrowsAsync<OptionsValidationException>(async () =>
                await validator.ValidateAsync(cancellationToken));
        }
    }

    [Fact]
    public void Configuration_ShouldRejectMissingSection()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();

        Assert.Throws<InvalidOperationException>(() =>
            services.ConfigureBeatport2RssOptions<RssFeedOptions>(configuration));
    }
}
