using System.Globalization;

using Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Common.Pagination.Models;

using FluentResults;

using Moq;

using Xunit;

namespace Beatport2Rss.Api.Application.UnitTests.UseCases;

public sealed class ListSubscriptionsQueryTests
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;
    private readonly Mock<IBeatportClient> _client = new(MockBehavior.Strict);
    private readonly ListSubscriptionsQuery _query = new(UserId.Create(Guid.NewGuid()), new PaginationQuery(null, null, null), "techno", null);

    [Fact]
    public async Task MixedSearch_ContinuesAtTheFirstUndeliveredHit()
    {
        ArrangeHits(SubscriptionType.Artist, 3);
        ArrangeHits(SubscriptionType.Label, 42);
        var handler = CreateHandler();

        var first = (await handler.Handle(_query, _token)).Value;
        Assert.Equal(3, first.Dtos.Count(hit => hit.Type == SubscriptionType.Artist));
        Assert.Equal(Enumerable.Range(1, 17), first.Dtos.Where(hit => hit.Type == SubscriptionType.Label)
            .Select(hit => hit.BeatportId.Value));
        Assert.NotNull(first.Info.Next);

        var second = (await handler.Handle(_query with { Pagination = _query.Pagination with { Next = first.Info.Next } }, _token)).Value;
        Assert.All(second.Dtos, hit => Assert.Equal(SubscriptionType.Label, hit.Type));
        Assert.Equal(Enumerable.Range(18, 20), second.Dtos.Select(hit => hit.BeatportId.Value));
        Assert.NotNull(second.Info.Next);

        var last = (await handler.Handle(_query with { Pagination = _query.Pagination with { Next = second.Info.Next } }, _token)).Value;
        Assert.Equal(Enumerable.Range(38, 5), last.Dtos.Select(hit => hit.BeatportId.Value));
        Assert.Null(last.Info.Next);

        var mismatched = await handler.Handle(_query with { Search = "house", Pagination = _query.Pagination with { Next = first.Info.Next } }, _token);
        Assert.True(mismatched.IsFailed);
    }

    [Fact]
    public async Task MixedSearch_WithTwentyHitsFromEachType_ReturnsTwoBalancedPages()
    {
        ArrangeHits(SubscriptionType.Artist, 20);
        ArrangeHits(SubscriptionType.Label, 20);
        var handler = CreateHandler();

        var first = (await handler.Handle(_query, _token)).Value;
        Assert.Equal(20, first.Info.ItemsCount);
        Assert.Equal(10, first.Dtos.Count(hit => hit.Type == SubscriptionType.Artist));
        Assert.NotNull(first.Info.Next);

        var last = (await handler.Handle(_query with { Pagination = _query.Pagination with { Next = first.Info.Next } }, _token)).Value;
        Assert.Equal(20, last.Info.ItemsCount);
        Assert.Equal(10, last.Dtos.Count(hit => hit.Type == SubscriptionType.Artist));
        Assert.All(last.Dtos, hit => Assert.InRange(hit.BeatportId.Value, 11, 20));
        Assert.Null(last.Info.Next);
    }

    [Fact]
    public async Task FilteredSearch_WithAFullFinalUpstreamPage_DoesNotRequestBeyondIt()
    {
        ArrangeHits(SubscriptionType.Artist, 25);
        var query = _query with { Type = SubscriptionType.Artist };
        var handler = CreateHandler();

        var first = (await handler.Handle(query, _token)).Value;
        Assert.NotNull(first.Info.Next);
        var last = (await handler.Handle(query with { Pagination = _query.Pagination with { Next = first.Info.Next } }, _token)).Value;

        Assert.Equal(Enumerable.Range(21, 5), last.Dtos.Select(hit => hit.BeatportId.Value));
        Assert.Null(last.Info.Next);
        _client.Verify(client => client.SearchAsync<BeatportArtistDto>(It.Is<IReadOnlyDictionary<string, string?>>(parameters => parameters["page"] == "2"), _token), Times.Never);
    }

    [Fact]
    public async Task FilteredSearch_WithNoHits_ReturnsAnEmptyPage()
    {
        ArrangeHits(SubscriptionType.Artist, 0);
        var result = await CreateHandler()
            .Handle(_query with { Type = SubscriptionType.Artist }, _token);

        Assert.Empty(result.Value.Dtos);
        Assert.Null(result.Value.Info.Next);
    }

    [Fact]
    public async Task MixedSearch_WhenOneTypeFails_ReturnsAnUpstreamError()
    {
        ArrangeHits(SubscriptionType.Label, 10);
        _client.Setup(client => client.SearchAsync<BeatportArtistDto>(It.Is<IReadOnlyDictionary<string, string?>>(parameters => parameters["page"] == "1"), _token))
            .ReturnsAsync(Result.Fail<Page<BeatportNamedDto>>("Upstream failure"));

        var result = await CreateHandler().Handle(_query, _token);

        Assert.IsType<BadGatewayError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task CustomSize_CanNavigateBackAndRejectsChangedSize()
    {
        ArrangeHits(SubscriptionType.Artist, 3);
        ArrangeHits(SubscriptionType.Label, 9);
        var query = _query with { Pagination = new PaginationQuery(5, null, null) };
        var handler = CreateHandler();

        var first = (await handler.Handle(query, _token)).Value;
        Assert.Equal(5, first.Info.Size);
        Assert.Equal(12, first.Info.TotalItemsCount);
        Assert.Equal(3, first.Info.TotalCount);
        Assert.Null(first.Info.Previous);
        Assert.NotNull(first.Info.Next);

        var forward = query with { Pagination = query.Pagination with { Next = first.Info.Next } };
        var second = (await handler.Handle(forward, _token)).Value;
        Assert.All(second.Dtos, hit => Assert.Equal(SubscriptionType.Label, hit.Type));
        Assert.NotNull(second.Info.Previous);

        var backward = query with { Pagination = query.Pagination with { Previous = second.Info.Previous } };
        var repeated = (await handler.Handle(backward, _token)).Value;
        Assert.Equal(first.Dtos, repeated.Dtos);

        var changed = forward with { Pagination = forward.Pagination with { Size = 6 } };
        var invalid = await handler.Handle(changed, _token);
        Assert.True(Assert.Single(invalid.Errors).Metadata.ContainsKey("next"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public async Task InvalidSize_ReturnsValidationError(int size)
    {
        var result = await CreateHandler().Handle(_query with { Pagination = new PaginationQuery(size, null, null) }, _token);

        Assert.True(Assert.Single(result.Errors).Metadata.ContainsKey("size"));
        _client.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MalformedCursor_ReturnsValidationError()
    {
        var result = await CreateHandler().Handle(_query with { Pagination = _query.Pagination with { Next = "invalid" } }, _token);

        Assert.True(Assert.Single(result.Errors).Metadata.ContainsKey("next"));
        _client.VerifyNoOtherCalls();
    }

    private ListSubscriptionsQueryHandler CreateHandler() => new(_client.Object);

    private void ArrangeHits(SubscriptionType type, int count)
    {
        if (type == SubscriptionType.Artist)
        {
            ArrangeHits<BeatportArtistDto>(type, count);
        }
        else
        {
            ArrangeHits<BeatportLabelDto>(type, count);
        }
    }

    private void ArrangeHits<TBeatportDto>(SubscriptionType type, int count)
        where TBeatportDto : BeatportDto =>
        _client.Setup(client => client.SearchAsync<TBeatportDto>(
                It.Is<IReadOnlyDictionary<string, string?>>(parameters => parameters["q"] == "techno" && parameters["per_page"] == "25"),
                _token))
            .ReturnsAsync((IReadOnlyDictionary<string, string?> parameters, CancellationToken _) =>
            {
                const int size = 25;
                var page = int.Parse(parameters["page"]!, CultureInfo.InvariantCulture);
                var hits = Enumerable.Range(1, count)
                    .Skip((page - 1) * size)
                    .Take(size)
                    .Select(id => new BeatportNamedDto(id, "slug", $"{type} {id}"))
                    .ToArray();
                return Result.Ok(new Page<BeatportNamedDto>(
                    hits,
                    new PageInfo(size, hits.Length, count, page * size < count ? "next" : null, null)));
            });
}
