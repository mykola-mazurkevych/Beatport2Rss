using Beatport2Rss.Common.Email.Resend.Models;

namespace Beatport2Rss.Common.Email.Resend.Interfaces;

internal interface IEmailTemplateRenderer
{
    EmailContent Render(EmailTemplate emailTemplate, object emailData);
}
