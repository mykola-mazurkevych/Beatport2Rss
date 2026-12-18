using Beatport2Rss.Api.Application.Dtos.Sessions;
using Beatport2Rss.Api.Application.UseCases.Sessions.Commands;
using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Sessions.Commands;

public sealed class CreateSessionCommandValidationTests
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

    public static TheoryData<string?, bool> UserAgentCases => new()
    {
        { null, true },
        { string.Empty, true },
        { new string('u', MaxLengthConstants.UserAgent), true },
        { new string('u', MaxLengthConstants.UserAgent + 1), false },
    };

    public static TheoryData<string?, bool> IpAddressCases => new()
    {
        { null, false },
        { string.Empty, false },
        { "not-an-ip", false },
        { "127.0.0.1", true },
        { "::1", true },
        { "ffff:ffff:ffff:ffff:ffff:ffff:255.255.255.255", true },
        { new string('1', MaxLengthConstants.IpAddress + 1), false },
    };

    [Theory]
    [MemberData(nameof(EmailCases))]
    public async Task CreateSession_ValidatesEmail(string? email, bool valid) =>
        await AssertResult(new CreateSessionCommand(email, "password", null, "127.0.0.1", false), "EmailAddress", valid);

    [Theory]
    [MemberData(nameof(PasswordCases))]
    public async Task CreateSession_ValidatesPassword(string? password, bool valid) =>
        await AssertResult(new CreateSessionCommand("user@example.test", password, null, "127.0.0.1", false), "Password", valid);

    [Theory]
    [MemberData(nameof(UserAgentCases))]
    public async Task CreateSession_ValidatesUserAgent(string? userAgent, bool valid) =>
        await AssertResult(new CreateSessionCommand("user@example.test", "password", userAgent, "127.0.0.1", false), "UserAgent", valid);

    [Theory]
    [MemberData(nameof(IpAddressCases))]
    public async Task CreateSession_ValidatesIpAddress(string? ipAddress, bool valid) =>
        await AssertResult(new CreateSessionCommand("user@example.test", "password", null, ipAddress, false), "IpAddress", valid);

    [Fact]
    public async Task CreateSession_ReturnsErrorsForAllInvalidFields()
    {
        var result = await ValidationTestServices.SendCommand(
            new CreateSessionCommand(null, null, null, null, false),
            Result.Ok(new SessionDto(default, default, 0, default)));

        var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
        Assert.Equal(3, error.Metadata.Count);
        Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["EmailAddress"]));
        Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["Password"]));
        Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["IpAddress"]));
    }

    private static async Task AssertResult(CreateSessionCommand command, string propertyName, bool valid)
    {
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(new SessionDto(default, default, 0, default)));

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata[propertyName]));
        }
    }
}
