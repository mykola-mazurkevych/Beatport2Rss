using Beatport2Rss.Common.Email.Models;
using Beatport2Rss.Common.Email.Resend.Interfaces;
using Beatport2Rss.Common.Email.Resend.Models;
using Beatport2Rss.Common.Scriban.Interfaces;

namespace Beatport2Rss.Common.Email.Resend.Services;

internal sealed class EmailTemplateLoader(ITemplateLoader templateLoader) :
    IEmailTemplateLoader
{
    public async Task<EmailTemplate> LoadAsync<TEmailData>(CancellationToken cancellationToken = default)
        where TEmailData : EmailData
    {
        var templateType = typeof(TEmailData);
        const string suffix = nameof(EmailData);
        if (!templateType.Name.EndsWith(suffix, StringComparison.Ordinal) || templateType.Name.Length == suffix.Length)
        {
            throw new InvalidOperationException($"Email data type '{templateType.FullName}' must have a name ending in '{suffix}' with a non-empty prefix.");
        }

        var templateName = templateType.Name[..^suffix.Length];
        var resourcePrefix = $"{templateType.Assembly.GetName().Name}.EmailTemplates.{templateName}";

        var emailTemplate = new EmailTemplate(
            Subject: await templateLoader.LoadAsync<TEmailData>($"{resourcePrefix}.subject.scriban", cancellationToken),
            Html: await templateLoader.LoadAsync<TEmailData>($"{resourcePrefix}.html.scriban", cancellationToken),
            Text: await templateLoader.LoadAsync<TEmailData>($"{resourcePrefix}.text.scriban", cancellationToken));

        return emailTemplate;
    }
}
