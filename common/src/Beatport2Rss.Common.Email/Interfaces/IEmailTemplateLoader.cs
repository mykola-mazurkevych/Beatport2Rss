using Beatport2Rss.Common.Email.Models;

namespace Beatport2Rss.Common.Email.Interfaces;

public interface IEmailTemplateLoader
{
    Task<EmailTemplate> LoadAsync<TTemplate>(CancellationToken cancellationToken = default);
}