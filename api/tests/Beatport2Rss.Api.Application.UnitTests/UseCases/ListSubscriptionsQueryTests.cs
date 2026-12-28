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
    private readonly ListSubscriptionsQuery _query = new(UserId.Create(Guid.NewGuid()), new PaginationQuery(null, null, null), SubscriptionType.Artist, "techno");

    [Theory]
    [InlineData(SubscriptionType.Artist)]
    [InlineData(SubscriptionType.Label)]
    public async Task FilteredSearch_RequestsOneBeatportPagePerRequest(SubscriptionType type)
    {
        ArrangeHits(type, 25);
        var query = _query with { Type = type, Search = " techno " };
        var handler = CreateHandler();
        var first = (await handler.Handle(query, _token)).Value;
        Assert.NotNull(first.Info.Next);
        Assert.Equal(25, first.Info.TotalItemsCount);
        Assert.Equal(20, first.Info.Size);
        Assert.Equal(2, first.Info.TotalCount);

        var last = (await handler.Handle(query with { Pagination = query.Pagination with { Next = first.Info.Next } }, _token)).Value;
        Assert.Equal(Enumerable.Range(21, 5), last.Dtos.Select(hit => hit.BeatportId.Value));
        Assert.All(last.Dtos, hit => Assert.Equal(type, hit.Type));
        Assert.Null(last.Info.Next);
        Assert.Equal(2, _client.Invocations.Count);

        var validator = new ListSubscriptionsQueryValidator();
        var mismatched = await validator.ValidateAsync(
            query with { Search = "house", Pagination = query.Pagination with { Next = first.Info.Next } },
            _token);
        Assert.Equal("next", Assert.Single(mismatched.Errors).PropertyName);

        var differentType = type == SubscriptionType.Artist ? SubscriptionType.Label : SubscriptionType.Artist;
        var wrongFilter = await validator.ValidateAsync(
            query with { Type = differentType, Pagination = query.Pagination with { Next = first.Info.Next } },
            _token);
        Assert.Equal("next", Assert.Single(wrongFilter.Errors).PropertyName);
        Assert.Equal(2, _client.Invocations.Count);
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
    public async Task FilteredSearch_WhenBeatportFails_ReturnsAnUpstreamError()
    {
        _client.Setup(client => client.SearchAsync<BeatportArtistDto>(1, 20, It.IsAny<IReadOnlyDictionary<string, string?>>(), _token))
            .ReturnsAsync(Result.Fail<(IReadOnlyCollection<IBeatportDto>, int)>("Upstream failure"));

        var result = await CreateHandler().Handle(_query, _token);

        Assert.IsType<BadGatewayError>(Assert.Single(result.Errors));
    }

    [Fact]
    public async Task CustomSize_CanNavigateBackAndRejectsChangedSize()
    {
        ArrangeHits(SubscriptionType.Label, 12);
        var query = _query with { Type = SubscriptionType.Label, Pagination = new PaginationQuery(5, null, null) };
        var handler = CreateHandler();

        var first = (await handler.Handle(query, _token)).Value;
        Assert.Equal(5, first.Info.Size);
        Assert.Equal(12, first.Info.TotalItemsCount);
        Assert.Equal(3, first.Info.TotalCount);
        Assert.Null(first.Info.Previous);
        Assert.NotNull(first.Info.Next);

        var forward = query with { Pagination = query.Pagination with { Next = first.Info.Next } };
        var validator = new ListSubscriptionsQueryValidator();
        Assert.True((await validator.ValidateAsync(forward, _token)).IsValid);
        var second = (await handler.Handle(forward, _token)).Value;
        Assert.All(second.Dtos, hit => Assert.Equal(SubscriptionType.Label, hit.Type));
        Assert.NotNull(second.Info.Previous);

        var backward = query with { Pagination = query.Pagination with { Previous = second.Info.Previous } };
        Assert.True((await validator.ValidateAsync(backward, _token)).IsValid);
        var repeated = (await handler.Handle(backward, _token)).Value;
        Assert.Equal(first.Dtos, repeated.Dtos);

        var changed = forward with { Pagination = forward.Pagination with { Size = 6 } };
        var invalid = await validator.ValidateAsync(changed, _token);
        Assert.Equal("next", Assert.Single(invalid.Errors).PropertyName);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Validator_RejectsSizeOutsideSupportedRange(int size)
    {
        var query = _query with { Pagination = new PaginationQuery(size, null, null) };
        var result = new ListSubscriptionsQueryValidator().Validate(query);

        Assert.Equal("size", Assert.Single(result.Errors).PropertyName);
    }

    [Theory]
    [InlineData("invalid", null, "next")]
    [InlineData(null, "invalid", "previous")]
    [InlineData("e30", null, "next")]
    public void Validator_RejectsMalformedCursor(string? next, string? previous, string property)
    {
        var query = _query with { Pagination = new PaginationQuery(null, next, previous) };
        var result = new ListSubscriptionsQueryValidator().Validate(query);

        Assert.Equal(property, Assert.Single(result.Errors).PropertyName);
    }

    [Fact]
    public async Task Validator_RejectsBothDirectionsEvenWithValidCursors()
    {
        ArrangeHits(SubscriptionType.Artist, 25);
        var first = (await CreateHandler().Handle(_query, _token)).Value;
        Assert.NotNull(first.Info.Next);
        var query = _query with { Pagination = new PaginationQuery(null, first.Info.Next, first.Info.Next) };

        var result = await new ListSubscriptionsQueryValidator().ValidateAsync(query, _token);

        Assert.Equal("next", Assert.Single(result.Errors).PropertyName);
    }

    [Fact]
    public async Task CursorPastTheCurrentResultCount_ReturnsEmptyUpstreamPageWithMetadata()
    {
        ArrangeHits(SubscriptionType.Artist, 25);
        var handler = CreateHandler();
        var first = (await handler.Handle(_query, _token)).Value;
        Assert.NotNull(first.Info.Next);
        ArrangeHits(SubscriptionType.Artist, 10);

        var query = _query with { Pagination = _query.Pagination with { Next = first.Info.Next } };
        var result = await handler.Handle(query, _token);

        Assert.Empty(result.Value.Dtos);
        Assert.Equal(0, result.Value.Info.ItemsCount);
        Assert.Equal(10, result.Value.Info.TotalItemsCount);
        Assert.Null(result.Value.Info.Next);
        Assert.NotNull(result.Value.Info.Previous);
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
