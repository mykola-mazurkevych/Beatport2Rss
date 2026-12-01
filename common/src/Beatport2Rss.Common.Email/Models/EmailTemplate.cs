using Scriban;

namespace Beatport2Rss.Common.Email.Models;

internal sealed record EmailTemplate(
    Template Subject,
    Template Html,
    Template Text);