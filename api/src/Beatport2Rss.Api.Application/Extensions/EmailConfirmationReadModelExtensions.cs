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
    }
}