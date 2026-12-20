using Beatport2Rss.Common.Email.Models;
using Beatport2Rss.Common.Email.Resend.Models;

namespace Beatport2Rss.Common.Email.Resend.Interfaces;

internal interface IEmailTemplateLoader
{
    Task<EmailTemplate> LoadAsync<TEmailData>(CancellationToken cancellationToken = default)
        where TEmailData : EmailData;
}
