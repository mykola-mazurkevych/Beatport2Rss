using System.Globalization;

using Beatport2Rss.Api.Application.Interfaces.Services.Email;
using Beatport2Rss.Api.Application.Options;
using Beatport2Rss.Api.Infrastructure.EmailTemplates;
using Beatport2Rss.Common.Email;
using Beatport2Rss.Common.Email.Interfaces;
using Beatport2Rss.Common.Email.Models;

using Microsoft.Extensions.Options;

namespace Beatport2Rss.Api.Infrastructure.Services.Email;

internal sealed class ConfirmationEmailSender(
    IEmailClient emailClient,
    IOptions<EmailConfirmationOptions> emailConfirmationOptions) :
    IConfirmationEmailSender
{
    private static readonly Task<EmailTemplate> Template =
        EmailTemplateLoader.FromEmbeddedResourcesAsync(
            typeof(ConfirmationEmailSender).Assembly,
            "Beatport2Rss.Api.Infrastructure.EmailTemplates.ConfirmationEmail");

    private readonly EmailConfirmationOptions _emailConfirmationOptions = emailConfirmationOptions.Value;

    public async Task SendAsync(
        ConfirmationEmailData data,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        var content = EmailTemplateRenderer.Render(
            await Template.WaitAsync(cancellationToken),
            new ConfirmationEmailTemplateModel(
                data.RecipientName,
                data.LifetimeInHours,
                data.ExpiresAt.ToUniversalTime().ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture),
                data.ConfirmationLink));
        await emailClient.SendAsync(
            new EmailMessage(
                _emailConfirmationOptions.From,
                new EmailRecipient(data.RecipientAddress, data.RecipientName),
                content),
            idempotencyKey,
            cancellationToken);
    }
}
