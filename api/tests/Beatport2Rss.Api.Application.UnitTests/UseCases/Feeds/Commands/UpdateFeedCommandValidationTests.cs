using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Feeds.Commands;

public sealed class UpdateFeedCommandValidationTests
{
    public static TheoryData<string?, bool> NameCases => new()
    {
        { null, false },
        { string.Empty, false },
        { "  ", false },
        { new string('n', MaxLengthConstants.FeedName), true },
        { new string('n', MaxLengthConstants.FeedName + 1), false },
    };

    public static TheoryData<string?, bool> AuthorCases => new()
    {
        { null, true },
        { string.Empty, false },
        { "  ", false },
        { new string('a', MaxLengthConstants.AuthorName), true },
        { new string('a', MaxLengthConstants.AuthorName + 1), false },
    };

    [Theory]
    [MemberData(nameof(NameCases))]
    public async Task UpdateFeed_ValidatesName(string? name, bool valid)
    {
        var command = new UpdateFeedCommand(UserId.Create(Guid.NewGuid()), Slug.Create("feed"), name, null, null, true, false);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(Slug.Create("feed")));

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["Name"]));
        }
    }

    [Theory]
    [MemberData(nameof(AuthorCases))]
    public async Task UpdateFeed_ValidatesOptionalAuthorName(string? author, bool valid)
    {
        var command = new UpdateFeedCommand(UserId.Create(Guid.NewGuid()), Slug.Create("feed"), "Feed", author, null, true, false);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(Slug.Create("feed")));

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["AuthorName"]));
        }
    }

    [Fact]
    public async Task UpdateFeed_AllowsLongDescription()
    {
        var command = new UpdateFeedCommand(
            UserId.Create(Guid.NewGuid()),
            Slug.Create("feed"),
            "Feed",
            null,
            new string('d', 10_000),
            true,
            false);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(Slug.Create("feed")));

        Assert.True(result.IsSuccess);
    }
}
