using Scriban;

namespace Beatport2Rss.Common.Email.Models;

public sealed record EmailTemplate(
    Template Subject,
    Template Html,
    Template Text);