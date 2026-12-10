using Beatport2Rss.Common.Scriban.Interfaces;

using Scriban;

namespace Beatport2Rss.Common.Scriban.Services;

public sealed class TemplateLoader :
    ITemplateLoader
{
    public async Task<Template> LoadAsync<TTemplateData>(string sourceFilePath, CancellationToken cancellationToken = default)
        where TTemplateData : class
    {
        var resourceStream =
            typeof(TTemplateData).Assembly.GetManifestResourceStream(sourceFilePath) ??
            throw new InvalidOperationException($"Embedded template resource '{sourceFilePath}' was not found.");

        using var streamReader = new StreamReader(resourceStream);
        var content = await streamReader.ReadToEndAsync(cancellationToken);
        var template = Template.Parse(content, sourceFilePath);

        return template.HasErrors
            ? throw new InvalidOperationException($"Template '{sourceFilePath}' is invalid: {string.Join("; ", template.Messages)}")
            : template;
    }
}