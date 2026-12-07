using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Users.Commands;

public sealed class UpdateUserPasswordCommandValidationTests
{
    public static TheoryData<string?, bool> PasswordCases => new()
    {
        { null, false },
        { string.Empty, false },
        { "  ", false },
        { new string('p', MinLengthConstants.Password - 1), false },
        { new string('p', MinLengthConstants.Password), true },
        { new string('p', MaxLengthConstants.Password), true },
        { new string('p', MaxLengthConstants.Password + 1), false },
    };

    [Theory]
    [MemberData(nameof(PasswordCases))]
    public async Task UpdateUserPassword_ValidatesPassword(string? password, bool valid)
    {
        var command = new UpdateUserPasswordCommand(UserId.Create(Guid.NewGuid()), password!);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok());

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["Password"]));
        }
    }
}
