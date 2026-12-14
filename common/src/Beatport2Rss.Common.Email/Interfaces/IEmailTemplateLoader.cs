using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Common.Email.Interfaces;

internal interface IEmailTemplateLoader
{
    Task<EmailTemplate> LoadAsync<TEmailData>(CancellationToken cancellationToken = default)
        where TEmailData : EmailData;
}
