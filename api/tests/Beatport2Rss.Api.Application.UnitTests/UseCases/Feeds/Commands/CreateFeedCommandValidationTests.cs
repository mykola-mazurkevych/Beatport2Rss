using Beatport2Rss.Api.Application.UseCases.Feeds.Commands;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Constants;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Feeds.Commands;

public sealed class CreateFeedCommandValidationTests
{
    public static TheoryData<string?, bool> NameCases => new()
    {
        { null, false },
        { string.Empty, false },
        { "  ", false },
        { new string('n', MaxLengthConstants.FeedName), true },
    };

    public static TheoryData<string?, bool> AuthorCases => new()
    {
        { null, true },
        { string.Empty, false },
        { "  ", false },
        { new string('a', MaxLengthConstants.AuthorName), true },
        { new string('a', MaxLengthConstants.AuthorName + 1), false },
    };

    [Fact]
    public async Task CreateFeed_WhenNameIsTooLong_ReturnsValidationError()
    {
        var command = new CreateFeedCommand(
            UserId.Create(Guid.NewGuid()), new string('n', MaxLengthConstants.FeedName + 1), null, null, true);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(Slug.Create("created")));

        var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
        Assert.Equal(
            [$"Feed name must be at most {MaxLengthConstants.FeedName} characters long."],
            Assert.IsType<string[]>(error.Metadata["Name"]));
    }

    [Theory]
    [MemberData(nameof(NameCases))]
    public async Task CreateFeed_ValidatesName(string? name, bool valid)
    {
        var command = new CreateFeedCommand(UserId.Create(Guid.NewGuid()), name, null, null, true);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(Slug.Create("created")));

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["Name"]));
        }
    }

    [Theory]
    [MemberData(nameof(AuthorCases))]
    public async Task CreateFeed_ValidatesOptionalAuthorName(string? author, bool valid)
    {
        var command = new CreateFeedCommand(UserId.Create(Guid.NewGuid()), "Feed", author, null, true);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(Slug.Create("created")));

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["AuthorName"]));
        }
    }

    [Fact]
    public async Task CreateFeed_AllowsLongDescription()
    {
        var command = new CreateFeedCommand(
            UserId.Create(Guid.NewGuid()),
            "Feed",
            null,
            new string('d', 10_000),
            true);
        var result = await ValidationTestServices.SendCommand(command, Result.Ok(Slug.Create("created")));

        Assert.True(result.IsSuccess);
    }
}
