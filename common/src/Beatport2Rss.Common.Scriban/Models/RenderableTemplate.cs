using Scriban;

namespace Beatport2Rss.Common.Scriban.Models;

public sealed class RenderableTemplate
{
    private readonly Template _template;

    internal RenderableTemplate(Template template) => _template = template;

    public string Render(object model) => _template.Render(model);
}
