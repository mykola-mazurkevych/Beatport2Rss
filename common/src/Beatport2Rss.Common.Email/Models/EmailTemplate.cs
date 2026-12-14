using Beatport2Rss.Common.Scriban.Models;

namespace Beatport2Rss.Common.Email.Models;

internal sealed record EmailTemplate(
    RenderableTemplate Subject,
    RenderableTemplate Html,
    RenderableTemplate Text);
