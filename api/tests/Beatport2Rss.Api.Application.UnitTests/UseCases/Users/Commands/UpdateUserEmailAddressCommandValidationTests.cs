using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Users.Commands;

public sealed class UpdateUserEmailAddressCommandValidationTests
{
    public static TheoryData<string?, bool> EmailCases => new()
    {
        { null, false },
        { string.Empty, false },
        { "  ", false },
        { "invalid", false },
        { "user@example.test", true },
        { new string('e', MaxLengthConstants.EmailAddress - "@example.test".Length) + "@example.test", true },
        { new string('e', MaxLengthConstants.EmailAddress - "@example.test".Length + 1) + "@example.test", false },
    };

    [Theory]
    [MemberData(nameof(EmailCases))]
    public async Task UpdateUserEmailAddress_ValidatesEmail(string? email, bool valid)
    {
        var command = new UpdateUserEmailAddressCommand(UserId.Create(Guid.NewGuid()), email!);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok());

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["EmailAddress"]));
        }
    }
}
