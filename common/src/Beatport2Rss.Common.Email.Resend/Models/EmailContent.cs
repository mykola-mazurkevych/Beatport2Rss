namespace Beatport2Rss.Common.Email.Resend.Models;

internal sealed record EmailContent(
    string Subject,
    string HtmlBody,
    string TextBody);
