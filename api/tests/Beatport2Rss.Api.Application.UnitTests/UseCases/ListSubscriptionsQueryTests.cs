using Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;
using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Interfaces.Models;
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
    private readonly ListSubscriptionsQuery _query = new(UserId.Create(Guid.NewGuid()), new OffsetPaginationParameters(null, null), SubscriptionType.Artist, "techno");

    [Theory]
    [InlineData(SubscriptionType.Artist)]
    [InlineData(SubscriptionType.Label)]
    public async Task FilteredSearch_RequestsOneBeatportPagePerRequest(SubscriptionType type)
    {
        ArrangeHits(type, 25);
        var query = _query with { Type = type, Search = " techno " };
        var handler = CreateHandler();
        var first = (await handler.Handle(query, _token)).Value;
        Assert.Equal(1, first.Info.PageNumber);
        Assert.Equal(25, first.Info.TotalItemsCount);
        Assert.Equal(20, first.Info.Size);
        Assert.Equal(2, first.Info.TotalCount);

        var last = (await handler.Handle(query with { Pagination = new OffsetPaginationParameters(size: null, pageNumber: 2) }, _token)).Value;
        Assert.Equal(Enumerable.Range(21, 5), last.Dtos.Select(hit => hit.BeatportId.Value));
        Assert.All(last.Dtos, hit => Assert.Equal(type, hit.Type));
        Assert.Equal(2, last.Info.PageNumber);
        Assert.Equal(5, last.Info.ItemsCount);
        Assert.Equal(2, _client.Invocations.Count);
    }

    [Fact]
    public async Task FilteredSearch_WithNoHits_ReturnsAnEmptyPage()
    {
        ArrangeHits(SubscriptionType.Artist, 0);
        var result = await CreateHandler()
            .Handle(_query with { Type = SubscriptionType.Artist }, _token);

        Assert.Empty(result.Value.Dtos);
        Assert.Equal(new OffsetPageInfo(1, 20, 0, 0), result.Value.Info);
        Assert.Equal(0, result.Value.Info.TotalCount);
    }

    [Fact]
    public async Task FilteredSearch_WhenBeatportFails_ReturnsAnUpstreamError()
    {
        _client.Setup(client => client.SearchAsync<BeatportArtistDto>(1, 20, It.IsAny<IReadOnlyDictionary<string, string?>>(), _token))
            .ReturnsAsync(Result.Fail<(IReadOnlyCollection<IBeatportDto>, int)>("Upstream failure"));

        var result = await CreateHandler().Handle(_query, _token);

        Assert.IsType<BadGatewayError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task CustomSize_ReturnsTheRequestedPageWithCounts()
    {
        ArrangeHits(SubscriptionType.Label, 12);
        var query = _query with { Type = SubscriptionType.Label, Pagination = new OffsetPaginationParameters(size: 5, pageNumber: 2) };

        var page = (await CreateHandler().Handle(query, _token)).Value;
        Assert.Equal(Enumerable.Range(6, 5), page.Dtos.Select(hit => hit.BeatportId.Value));
        Assert.All(page.Dtos, hit => Assert.Equal(SubscriptionType.Label, hit.Type));
        Assert.Equal(new OffsetPageInfo(2, 5, 5, 12), page.Info);
        Assert.Equal(3, page.Info.TotalCount);
        Assert.Single(_client.Invocations);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(101, 100)]
    public async Task SizeOutsideSupportedRange_UsesSafePageSize(int size, int expectedSize)
    {
        ArrangeHits(SubscriptionType.Artist, 1);
        var query = _query with { Pagination = new OffsetPaginationParameters(size, pageNumber: null) };

        var result = await CreateHandler().Handle(query, _token);

        Assert.Equal(expectedSize, result.Value.Info.Size);
        Assert.Equal(1, result.Value.Info.TotalCount);
        _client.Verify(
            client => client.SearchAsync<BeatportArtistDto>(1, expectedSize, It.IsAny<IReadOnlyDictionary<string, string?>>(), _token),
            Times.Once);
    }

    [Fact]
    public async Task PagePastTheCurrentResultCount_ReturnsEmptyUpstreamPageWithMetadata()
    {
        ArrangeHits(SubscriptionType.Artist, 10);
        var query = _query with { Pagination = new OffsetPaginationParameters(size: null, pageNumber: 2) };
        var result = await CreateHandler().Handle(query, _token);
        Assert.Empty(result.Value.Dtos);
        Assert.Equal(new OffsetPageInfo(2, 20, 0, 10), result.Value.Info);
        Assert.Equal(1, result.Value.Info.TotalCount);
    }

    [Theory]
    [InlineData(SubscriptionType.Artist)]
    [InlineData(SubscriptionType.Label)]
    public void Validator_AcceptsDefinedTypes(SubscriptionType type)
    {
        var result = new ListSubscriptionsQueryValidator().Validate(_query with { Type = type });

        Assert.True(result.IsValid);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    public void Validator_RejectsUndefinedNumericTypes(int type)
    {
        var result = new ListSubscriptionsQueryValidator().Validate(_query with { Type = (SubscriptionType)type });

        Assert.Equal(nameof(ListSubscriptionsQuery.Type), Assert.Single(result.Errors).PropertyName);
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
        where TBeatportDto : IBeatportDto =>
        _client.Setup(client => client.SearchAsync<TBeatportDto>(
                It.IsAny<int>(),
                It.IsAny<int?>(),
                It.Is<IReadOnlyDictionary<string, string?>>(parameters => parameters["name"] == "techno"),
                _token))
            .ReturnsAsync((int page, int? perPage, IReadOnlyDictionary<string, string?> _, CancellationToken _) =>
            {
                var size = perPage!.Value;
                var hits = Enumerable.Range(1, count)
                    .Skip((page - 1) * size)
                    .Take(size)
                    .Select(id => new SearchHit(id, "slug", $"{type} {id}"))
                    .ToArray();
                return Result.Ok<(IReadOnlyCollection<IBeatportDto>, int)>((hits, count));
            });

    private sealed record SearchHit(int Id, string Slug, string Name) : IBeatportDto;
}
