namespace Beatport2Rss.Common.Email.Models;

public sealed record EmailContent(
    string Subject,
    string HtmlBody,
    string TextBody);