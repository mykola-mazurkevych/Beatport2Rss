using Beatport2Rss.Common.Scriban.Models;

namespace Beatport2Rss.Common.Scriban.Interfaces;

public interface ITemplateLoader
{
    Task<RenderableTemplate> LoadAsync<TTemplateData>(string sourceFilePath, CancellationToken cancellationToken = default)
        where TTemplateData : class;
}
