// ReSharper disable ClassNeverInstantiated.Local

using Beatport2Rss.Common.Email.Models;
using Beatport2Rss.Common.Email.Resend.Services;
using Beatport2Rss.Common.Scriban.Services;

using Xunit;

namespace Beatport2Rss.Common.Email.Resend.UnitTests;

public sealed class EmailTemplateLoaderTests
{
    [Fact]
    public async Task LoadAsync_RejectsTypeWithoutEmailDataSuffix()
    {
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new EmailTemplateLoader(new TemplateLoader()).LoadAsync<InvalidTemplate>(TestContext.Current.CancellationToken));

        Assert.Contains("EmailData", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LoadAsync_ReportsMissingResource()
    {
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => new EmailTemplateLoader(new TemplateLoader()).LoadAsync<MissingEmailData>(TestContext.Current.CancellationToken));

        Assert.Contains("EmailTemplates.Missing.subject.scriban", exception.Message, StringComparison.Ordinal);
    }

    private sealed record InvalidTemplate() : EmailData("sender@example.test", ("recipient@example.test", null));
    private sealed record MissingEmailData() : EmailData("sender@example.test", ("recipient@example.test", null));
}
