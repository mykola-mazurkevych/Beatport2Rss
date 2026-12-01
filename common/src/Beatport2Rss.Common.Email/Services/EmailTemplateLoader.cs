using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Models;

using Scriban;

namespace Beatport2Rss.Common.Email.Services;

internal sealed class EmailTemplateLoader :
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

        var emailTemplate = new EmailTemplate(
            Subject: await LoadAsync(templateType, templateName, "subject", cancellationToken),
            Html: await LoadAsync(templateType, templateName, "html", cancellationToken),
            Text: await LoadAsync(templateType, templateName, "text", cancellationToken));

        return emailTemplate;
    }

    private static async Task<Template> LoadAsync(Type templateType, string templateName, string format, CancellationToken cancellationToken)
    {
        var sourceFilePath = $"{templateType.Assembly.GetName().Name}.EmailTemplates.{templateName}.{format}.scriban";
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