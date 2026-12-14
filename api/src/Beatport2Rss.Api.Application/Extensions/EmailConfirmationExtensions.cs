using Beatport2Rss.Api.Domain.EmailConfirmations;
using Beatport2Rss.Common.Miscellaneous.Interfaces;

namespace Beatport2Rss.Api.Application.Extensions;

internal static class EmailConfirmationExtensions
{
    extension(IEmailConfirmation emailConfirmation)
    {
        public bool IsConfirmed =>
            emailConfirmation.ConfirmedAt.HasValue;

        public bool IsExpired(IClock clock) =>
            emailConfirmation.ExpiresAt <= clock.UtcNow;
    }
}
