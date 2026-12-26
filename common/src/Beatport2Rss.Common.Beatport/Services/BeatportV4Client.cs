// ReSharper disable ClassNeverInstantiated.Local

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Interfaces.Models;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.FluentResults.Extensions;

using FluentResults;

using Microsoft.Extensions.Options;

namespace Beatport2Rss.Common.Beatport.Services;

internal sealed class BeatportV4Client(
    HttpClient httpClient,
    IBeatportTokenProvider beatportTokenProvider,
    IOptions<JsonSerializerOptions> jsonSerializerOptions) :
    IBeatportClient
{
    private readonly JsonSerializerOptions _jsonSerializerOptions = jsonSerializerOptions.Value;

    public async Task<Result<TBeatportDto?>> GetAsync<TBeatportDto>(
        int beatportId,
        CancellationToken cancellationToken = default)
        where TBeatportDto : IBeatportDto
    {
        var httpRequestMessageResult = await InitializeHttpRequestMessageAsync($"{GetSegment<TBeatportDto>()}/{beatportId}/", cancellationToken);
        if (httpRequestMessageResult.IsFailed)
        {
            return Result.Fail(httpRequestMessageResult);
        }

        using var request = httpRequestMessageResult.Value;
        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        var beatportDto = await HandleResponseAsync<TBeatportDto>(response, cancellationToken);

        return beatportDto;
    }

    public async Task<Result<(IReadOnlyCollection<IBeatportDto> Items, int TotalItemsCount)>> SearchAsync<TBeatportDto>(
        IReadOnlyDictionary<string, string?> queryParameters,
        CancellationToken cancellationToken = default)
        where TBeatportDto : IBeatportDto
    {
        List<IBeatportDto> items = [];
        int totalItemsCount;

        var page = 1;

        do
        {
            var searchResult = await SearchAsync<TBeatportDto>(page, perPage: null, queryParameters, cancellationToken);
            if (searchResult.IsFailed)
            {
                return Result.Fail(searchResult);
            }

            (IReadOnlyCollection<IBeatportDto> pageItems, totalItemsCount) = searchResult.Value;
            items.AddRange(pageItems);

            if (pageItems.Count == 0)
            {
                break;
            }

            page++;
        }
        while (true);

        return (items.AsReadOnly(), totalItemsCount);
    }

    public async Task<Result<(IReadOnlyCollection<IBeatportDto> Items, int TotalItemsCount)>> SearchAsync<TBeatportDto>(
        int page,
        int? perPage,
        IReadOnlyDictionary<string, string?> queryParameters,
        CancellationToken cancellationToken = default)
        where TBeatportDto : IBeatportDto
    {
        var parameters = new Dictionary<string, string?>(queryParameters)
        {
            ["page"] = page.ToString(CultureInfo.InvariantCulture),
            ["per_page"] = perPage?.ToString(CultureInfo.InvariantCulture),
        };

        var query = string.Join(
            separator: "&",
            values: parameters.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value ?? string.Empty)}"));
        var httpRequestMessageResult = await InitializeHttpRequestMessageAsync($"{GetSegment<TBeatportDto>()}/?{query}", cancellationToken);
        if (httpRequestMessageResult.IsFailed)
        {
            return Result.Fail(httpRequestMessageResult);
        }

        using var request = httpRequestMessageResult.Value;
        using var response = await httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

        var pagedResult = await HandleResponseAsync<BeatportPagedResponse>(response, cancellationToken);
        if (pagedResult.IsFailed)
        {
            return Result.Fail(pagedResult);
        }

        var pagedResponse = pagedResult.Value!;

        return (Items: pagedResponse.Results, TotalItemsCount: pagedResponse.Count.GetValueOrDefault());
    }

    private static string GetSegment<TBeatportDto>() =>
        typeof(TBeatportDto).Name switch
        {
            nameof(BeatportArtistDto) => "artists",
            nameof(BeatportLabelDto) => "labels",
            nameof(BeatportReleaseDto) => "releases",
            nameof(BeatportTrackDto) => "tracks",
            _ => throw new InvalidOperationException($"Beatport dto type '{nameof(TBeatportDto)}' is not supported"),
        };

    private async Task<Result<HttpRequestMessage>> InitializeHttpRequestMessageAsync(
        string uriString,
        CancellationToken cancellationToken)
    {
        var requestUri = new Uri(uriString, UriKind.Relative);
        var accessTokenResult = await beatportTokenProvider.ProvideAsync(cancellationToken).ConfigureAwait(false);
        if (accessTokenResult.IsFailed)
        {
            return Result.Fail(accessTokenResult);
        }

        var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Version = HttpVersion.Version11;
        request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessTokenResult.Value);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Beatport2Rss", "1.0"));

        return request;
    }

    private async Task<Result<TDto?>> HandleResponseAsync<TDto>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        if (response.StatusCode == HttpStatusCode.OK)
        {
            return await response.Content.ReadFromJsonAsync<TDto>(_jsonSerializerOptions, cancellationToken);
        }

        var errorMessage = await GetErrorMessageAsync(response, cancellationToken);

        return response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => Result.Unauthorized(errorMessage),
            HttpStatusCode.Forbidden => Result.Forbidden(errorMessage),
            HttpStatusCode.NotFound => Result.NotFound(errorMessage),
            HttpStatusCode.RequestTimeout => Result.RequestTimeout(errorMessage),
            HttpStatusCode.TooManyRequests => Result.TooManyRequests(errorMessage),
            _ when (int)response.StatusCode is >= 500 and <= 599 => Result.Transient(errorMessage, response.StatusCode),
            _ => Result.Fail(errorMessage),
        };
    }

    private async Task<string> GetErrorMessageAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var status = $"{(int)response.StatusCode} {response.ReasonPhrase}".Trim();
        var contentAsString = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

        string? detail = null;
        try
        {
            detail = JsonSerializer.Deserialize<BeatportDetailedResponse>(contentAsString, _jsonSerializerOptions)?.Detail;
        }
        catch (JsonException)
        {
        }

        var errorMessage = string.IsNullOrEmpty(detail)
            ? status
            : $"{status}: {detail}";

        return errorMessage;
    }

    private sealed record BeatportSearchDto(
        [property: JsonPropertyName("id")] int Id,
        [property: JsonPropertyName("slug")] string Slug,
        [property: JsonPropertyName("name")] string Name) :
        IBeatportDto;

    private sealed record BeatportPagedResponse(
        [property: JsonPropertyName("results")] IReadOnlyCollection<BeatportSearchDto> Results,
        [property: JsonPropertyName("count")] int? Count);

    private sealed record BeatportDetailedResponse(
        [property: JsonPropertyName("detail")] string? Detail);
}
