using Beatport2Rss.Api.Application.ReadModels.EmailConfirmations;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

namespace Beatport2Rss.Api.Application.Extensions;

internal static class EmailConfirmationReadModelExtensions
{
    extension(EmailConfirmationReadModel emailConfirmationReadModel)
    {
        public bool IsConfirmed => emailConfirmationReadModel.ConfirmedAt.HasValue;

        public bool IsExpired(IClock clock) =>
            emailConfirmationReadModel.ExpiresAt <= clock.UtcNow;
        
        public string? RecipientName
        {
            get
            {
                List<string?> names = [emailConfirmationReadModel.FirstName?.Trim(), emailConfirmationReadModel.LastName?.Trim()];
                var displayName = string.Join(", ", names.Where(name => !string.IsNullOrEmpty(name)));

                return string.IsNullOrEmpty(displayName) 
                    ? null 
                    : displayName;
            }
        }
    }
}