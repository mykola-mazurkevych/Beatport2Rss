using System.Security.Cryptography;

using Beatport2Rss.Api.Application.Interfaces.Services.Misc;

using Microsoft.AspNetCore.DataProtection;

namespace Beatport2Rss.Api.Infrastructure.Services.Misc;

internal sealed class SubscriptionSearchCursorProtector(IDataProtectionProvider protectionProvider) :
    ISubscriptionSearchCursorProtector
{
    private readonly IDataProtector _protector = protectionProvider.CreateProtector("SubscriptionSearchCursor");

    public string Protect(string cursor) => _protector.Protect(cursor);

    public string? Unprotect(string cursor)
    {
        try
        {
            return _protector.Unprotect(cursor);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }
    }
}
