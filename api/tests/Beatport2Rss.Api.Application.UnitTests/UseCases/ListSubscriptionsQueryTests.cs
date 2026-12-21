using Beatport2Rss.Api.Application.Interfaces.Services.Misc;
using Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;

using FluentResults;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases;

public sealed class ListSubscriptionsQueryTests
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly Mock<IBeatportClient> _client = new(MockBehavior.Strict);
    private readonly ListSubscriptionsQuery _query = new(UserId.Create(Guid.NewGuid()), "techno", null, null);

    [Fact]
    public async Task MixedSearch_ContinuesAtTheFirstUndeliveredHit()
    {
        ArrangeHits(SubscriptionType.Artist, 3);
        ArrangeHits(SubscriptionType.Label, 42);
        var handler = CreateHandler();

        var first = (await handler.Handle(_query, _token)).Value;
        Assert.Equal(3, first.Items.Count(hit => hit.Type == SubscriptionType.Artist));
        Assert.Equal(Enumerable.Range(1, 17), first.Items.Where(hit => hit.Type == SubscriptionType.Label)
            .Select(hit => hit.BeatportId.Value));
        Assert.NotNull(first.Next);

        var second = (await handler.Handle(_query with { Next = first.Next }, _token)).Value;
        Assert.All(second.Items, hit => Assert.Equal(SubscriptionType.Label, hit.Type));
        Assert.Equal(Enumerable.Range(18, 20), second.Items.Select(hit => hit.BeatportId.Value));
        Assert.NotNull(second.Next);

        var last = (await handler.Handle(_query with { Next = second.Next }, _token)).Value;
        Assert.Equal(Enumerable.Range(38, 5), last.Items.Select(hit => hit.BeatportId.Value));
        Assert.Null(last.Next);

        var mismatched = await handler.Handle(_query with { Search = "house", Next = first.Next }, _token);
        Assert.True(mismatched.IsFailed);
    }

    [Fact]
    public async Task MixedSearch_WithTwentyHitsFromEachType_ReturnsTwoBalancedPages()
    {
        ArrangeHits(SubscriptionType.Artist, 20);
        ArrangeHits(SubscriptionType.Label, 20);
        var handler = CreateHandler();

        var first = (await handler.Handle(_query, _token)).Value;
        Assert.Equal(20, first.Items.Count);
        Assert.Equal(10, first.Items.Count(hit => hit.Type == SubscriptionType.Artist));
        Assert.NotNull(first.Next);

        var last = (await handler.Handle(_query with { Next = first.Next }, _token)).Value;
        Assert.Equal(20, last.Items.Count);
        Assert.Equal(10, last.Items.Count(hit => hit.Type == SubscriptionType.Artist));
        Assert.All(last.Items, hit => Assert.InRange(hit.BeatportId.Value, 11, 20));
        Assert.Null(last.Next);
    }

    [Fact]
    public async Task FilteredSearch_WithAFullFinalUpstreamPage_DoesNotRequestBeyondIt()
    {
        ArrangeHits(SubscriptionType.Artist, 25);
        var query = _query with { Type = "Artist" };
        var handler = CreateHandler();

        var first = (await handler.Handle(query, _token)).Value;
        Assert.NotNull(first.Next);
        var last = (await handler.Handle(query with { Next = first.Next }, _token)).Value;

        Assert.Equal(Enumerable.Range(21, 5), last.Items.Select(hit => hit.BeatportId.Value));
        Assert.Null(last.Next);
        _client.Verify(client => client.SearchAsync(SubscriptionType.Artist, "techno", 2, 25, _token), Times.Never);
    }

    [Fact]
    public async Task FilteredSearch_WithNoHits_ReturnsAnEmptyPage()
    {
        ArrangeHits(SubscriptionType.Artist, 0);
        var result = await CreateHandler()
            .Handle(_query with { Type = "Artist" }, _token);

        Assert.Empty(result.Value.Items);
        Assert.Null(result.Value.Next);
    }

    [Fact]
    public async Task MixedSearch_WhenOneTypeFails_ReturnsAnUpstreamError()
    {
        ArrangeHits(SubscriptionType.Label, 10);
        _client.Setup(client => client.SearchAsync(SubscriptionType.Artist, "techno", 1, 25, _token))
            .ReturnsAsync(Result.Fail<BeatportSearchPage>("Upstream failure"));

        var result = await CreateHandler().Handle(_query, _token);

        Assert.IsType<BadGatewayError>(Assert.Single(result.Errors));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("unknown")]
    public async Task InvalidType_ReturnsValidationError(string type)
    {
        var result = await CreateHandler().Handle(_query with { Type = type }, _token);

        Assert.True(Assert.Single(result.Errors).Metadata.ContainsKey("type"));
        _client.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task InvalidProtectedCursor_ReturnsValidationError()
    {
        var result = await CreateHandler().Handle(_query with { Next = "invalid" }, _token);

        Assert.True(Assert.Single(result.Errors).Metadata.ContainsKey("next"));
        _client.VerifyNoOtherCalls();
    }

    private ListSubscriptionsQueryHandler CreateHandler()
    {
        const string prefix = "protected-";
        var protector = new Mock<ISubscriptionSearchCursorProtector>(MockBehavior.Strict);
        protector.Setup(value => value.Protect(It.IsAny<string>())).Returns((string cursor) => prefix + cursor);
        protector.Setup(value => value.Unprotect(It.IsAny<string>())).Returns((string cursor) =>
            cursor.StartsWith(prefix, StringComparison.Ordinal) ? cursor[prefix.Length..] : null);
        return new ListSubscriptionsQueryHandler(_client.Object, protector.Object);
    }

    private void ArrangeHits(SubscriptionType type, int count) =>
        _client.Setup(client => client.SearchAsync(type, "techno", It.IsAny<int>(), 25, _token))
            .ReturnsAsync((SubscriptionType _, string _, int page, int size, CancellationToken _) =>
                Result.Ok(new BeatportSearchPage(
                    Enumerable.Range(1, count)
                        .Skip((page - 1) * size)
                        .Take(size)
                        .Select(id => new BeatportSearchHit(id, $"{type} {id}"))
                        .ToArray(),
                    HasNext: page * size < count)));
}
