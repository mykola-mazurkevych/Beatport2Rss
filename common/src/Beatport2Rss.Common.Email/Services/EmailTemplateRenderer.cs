using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Common.Email.Services;

internal sealed class EmailTemplateRenderer :
    IEmailTemplateRenderer
{
    public EmailContent Render(EmailTemplate emailTemplate, object model) =>
        new(emailTemplate.Subject.Render(model).TrimEnd('\r', '\n'),
            emailTemplate.Html.Render(model),
            emailTemplate.Text.Render(model));
}