namespace Beatport2Rss.Api.Infrastructure.EmailTemplates;

internal sealed record ConfirmationEmailTemplateModel(
    string? RecipientName,
    int LifetimeInHours,
    string ExpiresAt,
    string ConfirmationLink);