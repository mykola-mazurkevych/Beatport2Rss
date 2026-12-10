using Scriban;

namespace Beatport2Rss.Common.Scriban.Interfaces;

public interface ITemplateLoader
{
    Task<Template> LoadAsync<TTemplateData>(string sourceFilePath, CancellationToken cancellationToken = default)
        where TTemplateData : class;
}