using Beatport2Rss.Common.Email.Resend.Interfaces;
using Beatport2Rss.Common.Email.Resend.Models;

namespace Beatport2Rss.Common.Email.Resend.Services;

internal sealed class EmailTemplateRenderer :
    IEmailTemplateRenderer
{
    public EmailContent Render(EmailTemplate emailTemplate, object emailData) =>
        new(emailTemplate.Subject.Render(emailData).TrimEnd('\r', '\n'),
            emailTemplate.Html.Render(emailData),
            emailTemplate.Text.Render(emailData));
}
