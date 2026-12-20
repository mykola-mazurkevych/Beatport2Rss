namespace Beatport2Rss.Api.Application.Interfaces.Services.Misc;

public interface ISubscriptionSearchCursorProtector
{
    string Protect(string cursor);
    string? Unprotect(string cursor);
}
