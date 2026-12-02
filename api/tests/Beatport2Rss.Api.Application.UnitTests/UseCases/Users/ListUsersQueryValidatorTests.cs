using Beatport2Rss.Api.Application.Interfaces.Querying.Paging;
using Beatport2Rss.Api.Application.Querying.Paging;
using Beatport2Rss.Api.Application.UseCases.Users.Queries;
using Beatport2Rss.Common.Domain.Users;
using Moq;
using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Users;

public sealed class ListUsersQueryValidatorTests
{
    [Theory]
    [InlineData(0, null, null, null)]
    [InlineData(101, null, null, null)]
    [InlineData(10, "bad", null, null)]
    [InlineData(10, null, "bad", null)]
    [InlineData(10, null, null, "not-an-email")]
    [InlineData(10, "ok", "ok", null)]
    public void InvalidInputs_AreRejected(int size, string? next, string? previous, string? email)
    {
        var encoder = new Mock<ICursorEncoder>();
        Cursor<UserId>? decoded;
        encoder.Setup(x => x.TryDecode<UserId>(It.IsAny<string?>(), out decoded))
            .Returns((string? value, out Cursor<UserId>? cursor) =>
            {
                cursor = null;
                return value != "bad";
            });
        var validator = new ListUsersQueryValidator(encoder.Object);

        Assert.False(validator.Validate(new ListUsersQuery(email, new Pagination(size, next, previous))).IsValid);
    }
}
