using System.Reflection;

using Beatport2Rss.Common.Email.Models;

using Scriban;

namespace Beatport2Rss.Common.Email;

public static class EmailTemplateLoader
{
    public static async Task<EmailTemplate> FromEmbeddedResourcesAsync(
        Assembly assembly,
        string resourcePrefix,
        CancellationToken cancellationToken = default) =>
        new(Subject: await LoadAsync(assembly, $"{resourcePrefix}.subject.scriban", cancellationToken),
            Html: await LoadAsync(assembly, $"{resourcePrefix}.html.scriban", cancellationToken),
            Text: await LoadAsync(assembly, $"{resourcePrefix}.text.scriban", cancellationToken));

    private static async Task<Template> LoadAsync(Assembly assembly, string resourceName, CancellationToken cancellationToken)
    {
        await using var stream =
            assembly.GetManifestResourceStream(resourceName) ??
            throw new InvalidOperationException($"Embedded email template resource '{resourceName}' was not found.");
        using var streamReader = new StreamReader(stream);
        var streamContent = await streamReader.ReadToEndAsync(cancellationToken);

        return Parse(streamContent, resourceName);
    }

    private static Template Parse(string source, string name)
    {
        var template = Template.Parse(source, name);

        return template.HasErrors
            ? throw new InvalidOperationException($"Email template '{name}' is invalid: {string.Join("; ", template.Messages)}")
            : template;
    }
}