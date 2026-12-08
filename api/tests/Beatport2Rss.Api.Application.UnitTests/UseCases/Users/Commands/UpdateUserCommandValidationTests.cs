using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Users.Commands;

public sealed class UpdateUserCommandValidationTests
{
    private static readonly UserId UserId = UserId.Create(Guid.NewGuid());

    public static TheoryData<string?, bool> NameCases => new()
    {
        { null, true },
        { string.Empty, true },
        { new string('n', MaxLengthConstants.Name), true },
        { new string('n', MaxLengthConstants.Name + 1), false },
    };

    public static TheoryData<string?, bool> CountryCases => new()
    {
        { null, true },
        { string.Empty, true },
        { "UA", true },
        { new string('c', MaxLengthConstants.CountryCode + 1), false },
    };

    [Theory]
    [MemberData(nameof(NameCases))]
    public async Task UpdateUser_ValidatesFirstName(string? name, bool valid) =>
        await AssertResult(new UpdateUserCommand(UserId, name, null, null), "FirstName", valid);

    [Theory]
    [MemberData(nameof(NameCases))]
    public async Task UpdateUser_ValidatesLastName(string? name, bool valid) =>
        await AssertResult(new UpdateUserCommand(UserId, null, name, null), "LastName", valid);

    [Theory]
    [MemberData(nameof(CountryCases))]
    public async Task UpdateUser_ValidatesCountryCode(string? country, bool valid) =>
        await AssertResult(new UpdateUserCommand(UserId, null, null, country), "CountryCode", valid);

    private static async Task AssertResult(UpdateUserCommand command, string propertyName, bool valid)
    {
        var result = await ValidationTestServices.SendCommand(command, Result.Ok());

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata[propertyName]));
        }
    }
}
