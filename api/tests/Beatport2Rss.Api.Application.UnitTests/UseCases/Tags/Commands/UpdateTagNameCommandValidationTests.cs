using Beatport2Rss.Api.Application.UseCases.Tags.Commands;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Tags.Commands;

public sealed class UpdateTagNameCommandValidationTests
{
    public static TheoryData<string?, bool> NameCases => new()
    {
        { null, false },
        { string.Empty, false },
        { "  ", false },
        { new string('n', MaxLengthConstants.TagName), true },
        { new string('n', MaxLengthConstants.TagName + 1), false },
    };

    [Theory]
    [MemberData(nameof(NameCases))]
    public async Task UpdateTagName_ValidatesName(string? name, bool valid)
    {
        var command = new UpdateTagNameCommand(UserId.Create(Guid.NewGuid()), Slug.Create("tag"), name);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(Slug.Create("tag")));

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["Name"]));
        }
    }
}
