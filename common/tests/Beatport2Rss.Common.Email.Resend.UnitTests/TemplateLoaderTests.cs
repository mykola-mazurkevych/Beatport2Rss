using Beatport2Rss.Common.Scriban.Services;

using Xunit;

namespace Beatport2Rss.Common.Email.Resend.UnitTests;

public sealed class TemplateLoaderTests
{
    [Fact]
    public async Task LoadAsync_ReportsSyntaxErrorsFromTemplateDataAssembly()
    {
        const string resourceName = "Beatport2Rss.Common.Email.Resend.UnitTests.Templates.Invalid.scriban";
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => new TemplateLoader().LoadAsync<TestTemplateData>(resourceName, TestContext.Current.CancellationToken));

        Assert.Contains($"Template '{resourceName}' is invalid:", exception.Message, StringComparison.Ordinal);
    }

    // ReSharper disable once ClassNeverInstantiated.Local
    private sealed class TestTemplateData;
}
