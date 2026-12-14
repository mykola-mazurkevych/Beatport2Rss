using Beatport2Rss.Api.Application.Dtos.Subscriptions;
using Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Subscriptions.Queries;

public sealed class GetSubscriptionQueryValidationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetSubscription_ValidatesSlug(bool valid)
    {
        var slug = valid ? Slug.Create("subscription") : default;
        var query = new GetSubscriptionQuery(UserId.Create(Guid.NewGuid()), slug);
        var response = new SubscriptionDto(
            default,
            default,
            default,
            Slug.Create("subscription"),
            new Uri("https://example.test/beatport"),
            new Uri("https://example.test/image"),
            null,
            []);
        var result = await ValidationTestServices.SendQuery(query, Result.Ok(response));

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["SubscriptionSlug"]));
        }
    }
}
