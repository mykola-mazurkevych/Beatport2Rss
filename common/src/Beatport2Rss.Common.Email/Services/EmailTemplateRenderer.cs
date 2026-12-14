using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Common.Email.Services;

internal sealed class EmailTemplateRenderer :
    IEmailTemplateRenderer
{
    public EmailContent Render(EmailTemplate emailTemplate, object emailData) =>
        new(emailTemplate.Subject.Render(emailData).TrimEnd('\r', '\n'),
            emailTemplate.Html.Render(emailData),
            emailTemplate.Text.Render(emailData));
}
