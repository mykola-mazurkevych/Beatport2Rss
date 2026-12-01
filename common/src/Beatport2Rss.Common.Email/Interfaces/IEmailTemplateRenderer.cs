using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Common.Email.Interfaces;

public interface IEmailTemplateRenderer
{
    EmailContent Render(EmailTemplate emailTemplate, object model);
}