using Beatport2Rss.Api.Application.Dtos.Tags;
using Beatport2Rss.Api.Application.UseCases.Tags.Commands;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Tags.Commands;

public sealed class CreateTagCommandValidationTests
{
    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task CreateTag_ValidatesMaximumNameLength(int extraCharacters, bool valid)
    {
        var command = new CreateTagCommand(UserId.Create(Guid.NewGuid()), new string('n', MaxLengthConstants.TagName + extraCharacters));
        var response = new TagDto(default, default, Slug.Create("tag"), default);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(response));

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["Name"]));
        }
    }
}
