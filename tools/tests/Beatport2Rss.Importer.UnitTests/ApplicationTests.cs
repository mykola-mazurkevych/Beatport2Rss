using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Api.Infrastructure.Persistence;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;

using Microsoft.EntityFrameworkCore;

using Xunit;

namespace Beatport2Rss.Importer.UnitTests;

public sealed class ApplicationTests
{
    [Fact]
    public async Task EnsureUserExistsAcceptsExistingUserAndRejectsMissingUser()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var database = new ApiDbContext(new DbContextOptionsBuilder<ApiDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var existingId = UserId.Create(Guid.NewGuid());
        var missingId = UserId.Create(Guid.NewGuid());
        database.Users.Add(User.Create(
            existingId, DateTimeOffset.UtcNow, EmailAddress.Create("user@example.test"),
            PasswordHash.Create("hash"), null, null, UserStatus.Active, null, UserPlanIds.Demo));
        await database.SaveChangesAsync(cancellationToken);
        var application = new Application(database.Users.AsNoTracking(), []);

        await application.EnsureUserExistsAsync(existingId, cancellationToken);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => application.EnsureUserExistsAsync(missingId, cancellationToken));

        Assert.Contains(missingId.ToString(), error.Message, StringComparison.Ordinal);
    }
}
