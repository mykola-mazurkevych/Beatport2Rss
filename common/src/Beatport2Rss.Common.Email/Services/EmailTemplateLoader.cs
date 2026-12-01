using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Models;

using Scriban;

namespace Beatport2Rss.Common.Email.Services;

internal sealed class EmailTemplateLoader :
    IEmailTemplateLoader
{
    public async Task<EmailTemplate> LoadAsync<TTemplate>(CancellationToken cancellationToken = default)
    {
        var templateType = typeof(TTemplate);

        var emailTemplate = new EmailTemplate(
            Subject: await LoadAsync(templateType, "subject", cancellationToken),
            Html: await LoadAsync(templateType, "html", cancellationToken),
            Text: await LoadAsync(templateType, "text", cancellationToken));

        return emailTemplate;
    }

    private static async Task<Template> LoadAsync(Type templateType, string format, CancellationToken cancellationToken)
    {
        var templateTypeName =
            templateType.FullName ??
            throw new ArgumentException("Email template resource type must have a full name.", nameof(templateType));

        var sourceFilePath = $"{templateTypeName}.{format}.scriban";
        await using var stream =
            templateType.Assembly.GetManifestResourceStream(sourceFilePath) ??
            throw new InvalidOperationException($"Embedded email template resource '{sourceFilePath}' was not found.");

        using var streamReader = new StreamReader(stream);
        var streamContent = await streamReader.ReadToEndAsync(cancellationToken);

        return Parse(streamContent, sourceFilePath);
    }

    private static Template Parse(string source, string sourceFilePath)
    {
        var template = Template.Parse(source, sourceFilePath);

        return template.HasErrors
            ? throw new InvalidOperationException($"Email template '{sourceFilePath}' is invalid: {string.Join("; ", template.Messages)}")
            : template;
    }
}