using Beatport2Rss.Api.Application.UseCases.Users.Commands;
using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Users.Commands;

public sealed class CreateUserCommandValidationTests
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
    [MemberData(nameof(EmailCases))]
    public async Task CreateUser_ValidatesEmail(string? email, bool valid) =>
        await AssertResult(new CreateUserCommand(email, "password", null, null, null), "EmailAddress", valid);

    [Theory]
    [MemberData(nameof(PasswordCases))]
    public async Task CreateUser_ValidatesPassword(string? password, bool valid) =>
        await AssertResult(new CreateUserCommand("user@example.test", password, null, null, null), "Password", valid);

    [Theory]
    [MemberData(nameof(NameCases))]
    public async Task CreateUser_ValidatesFirstName(string? name, bool valid) =>
        await AssertResult(new CreateUserCommand("user@example.test", "password", name, null, null), "FirstName", valid);

    [Theory]
    [MemberData(nameof(NameCases))]
    public async Task CreateUser_ValidatesLastName(string? name, bool valid) =>
        await AssertResult(new CreateUserCommand("user@example.test", "password", null, name, null), "LastName", valid);

    [Theory]
    [MemberData(nameof(CountryCases))]
    public async Task CreateUser_ValidatesCountryCode(string? country, bool valid) =>
        await AssertResult(new CreateUserCommand("user@example.test", "password", null, null, country), "CountryCode", valid);

    private static async Task AssertResult(CreateUserCommand command, string propertyName, bool valid)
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
