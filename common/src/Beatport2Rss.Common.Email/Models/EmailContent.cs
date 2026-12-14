namespace Beatport2Rss.Common.Email.Models;

internal sealed record EmailContent(
    string Subject,
    string HtmlBody,
    string TextBody);
