using Beatport2Rss.Api.Application.Dtos.Sessions;
using Beatport2Rss.Api.Application.UseCases.Sessions.Commands;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Sessions.Commands;

public sealed class UpdateSessionCommandValidationTests
{
    public static TheoryData<string?, bool> RefreshTokenCases => new()
    {
        { null, false },
        { string.Empty, false },
        { "  ", false },
        { new string('t', ExactLengthConstants.RefreshToken - 1), false },
        { new string('t', ExactLengthConstants.RefreshToken), true },
        { new string('t', ExactLengthConstants.RefreshToken + 1), false },
    };

    [Theory]
    [MemberData(nameof(RefreshTokenCases))]
    public async Task UpdateSession_ValidatesRefreshToken(string? refreshToken, bool valid)
    {
        var command = new UpdateSessionCommand(SessionId.Create(Guid.NewGuid()), refreshToken, Guid.NewGuid());
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(new SessionDto(default, default, 0, default)));

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["RefreshToken"]));
        }
    }

    [Fact]
    public async Task UpdateSession_RejectsEmptyRotationId()
    {
        var command = new UpdateSessionCommand(
            SessionId.Create(Guid.NewGuid()), new string('t', ExactLengthConstants.RefreshToken), Guid.Empty);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(new SessionDto(default, default, 0, default)));

        var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
        Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["RotationId"]));
    }
}
