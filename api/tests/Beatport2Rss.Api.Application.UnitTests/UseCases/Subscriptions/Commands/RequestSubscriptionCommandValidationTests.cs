using Beatport2Rss.Api.Application.UseCases.Subscriptions.Commands;
using Beatport2Rss.Common.Domain.Beatport;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases.Subscriptions.Commands;

public sealed class RequestSubscriptionCommandValidationTests
{
    [Theory]
    [InlineData(SubscriptionType.Artist, true)]
    [InlineData(SubscriptionType.Label, true)]
    [InlineData((SubscriptionType)(-1), false)]
    [InlineData((SubscriptionType)2, false)]
    public async Task RequestSubscription_ValidatesType(SubscriptionType type, bool valid)
    {
        var command = new RequestSubscriptionCommand(type, BeatportId.Create(1));
        var result = await ValidationTestServices.SendCommand(command, Result.Ok());

        Assert.Equal(valid, result.IsSuccess);
        if (!valid)
        {
            var error = Assert.IsType<ValidationError>(Assert.Single(result.Errors));
            Assert.NotEmpty(Assert.IsType<string[]>(error.Metadata["Type"]));
        }
    }
}
