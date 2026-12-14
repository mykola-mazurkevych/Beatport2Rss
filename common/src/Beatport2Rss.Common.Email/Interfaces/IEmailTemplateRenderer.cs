using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Common.Email.Interfaces;

internal interface IEmailTemplateRenderer
{
    EmailContent Render(EmailTemplate emailTemplate, object emailData);
}
