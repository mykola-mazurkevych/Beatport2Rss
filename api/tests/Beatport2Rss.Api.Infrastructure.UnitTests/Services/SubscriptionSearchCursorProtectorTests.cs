using Beatport2Rss.Api.Infrastructure.Services.Misc;

using Microsoft.AspNetCore.DataProtection;

using Xunit;

namespace Beatport2Rss.Api.Infrastructure.UnitTests.Services;

public sealed class SubscriptionSearchCursorProtectorTests
{
    [Fact]
    public void Protect_RoundTripsAndRejectsUnprotectedInput()
    {
        const string cursor = "application-cursor";
        var protector = new SubscriptionSearchCursorProtector(new EphemeralDataProtectionProvider());

        var protectedCursor = protector.Protect(cursor);

        Assert.NotEqual(cursor, protectedCursor);
        Assert.Equal(cursor, protector.Unprotect(protectedCursor));
        Assert.Null(protector.Unprotect(cursor));
    }
}
