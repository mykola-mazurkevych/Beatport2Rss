// ReSharper disable ClassNeverInstantiated.Local

using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;

using Beatport2Rss.Common.Beatport.Interfaces;
using Beatport2Rss.Common.Beatport.Models;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.Pagination.Models;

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
        where TBeatportDto : BeatportDto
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

    public async Task<Result<Page<BeatportNamedDto>>> SearchAsync<TBeatportDto>(
        IReadOnlyDictionary<string, string?> queryParameters,
        CancellationToken cancellationToken = default)
        where TBeatportDto : BeatportDto
    {
        if (!int.TryParse(queryParameters.GetValueOrDefault("page"), CultureInfo.InvariantCulture, out var page) || page < 1 ||
            !int.TryParse(queryParameters.GetValueOrDefault("per_page"), CultureInfo.InvariantCulture, out var pageSize) || pageSize < 1)
        {
            return Result.Fail("Beatport search requires positive page and per_page parameters.");
        }

        var segment = GetSegment<TBeatportDto>();
        var query = string.Join(
            separator: "&",
            values: queryParameters.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value ?? string.Empty)}"));
        var path = segment is "artists" or "labels"
            ? $"search/?{query}&type={segment}"
            : $"{segment}/?{query}";

        try
        {
            var requestResult = await InitializeHttpRequestMessageAsync(path, cancellationToken);
            if (requestResult.IsFailed)
            {
                return Result.Fail(requestResult);
            }

            using var request = requestResult.Value;
            using var response = await httpClient.SendAsync(request, cancellationToken);
            Result<BeatportSearchResponse?> result;
            try
            {
                result = await HandleResponseAsync<BeatportSearchResponse>(response, cancellationToken);
            }
            catch (InvalidOperationException)
            {
                return Result.Fail("Beatport search response could not be decoded.");
            }

            if (result.IsFailed)
            {
                return Result.Fail(result);
            }

            var searchResponse = result.Value;
            var hits = segment switch
            {
                "artists" => searchResponse?.Artists,
                "labels" => searchResponse?.Labels,
                _ => searchResponse?.Results,
            };
            var offset = (page - 1L) * pageSize;
            if (searchResponse?.Count is not >= 0 || hits is null)
            {
                return Result.Fail("Invalid Beatport search response.");
            }

            var totalCount = searchResponse.Count.Value;
            var expectedCount = Math.Clamp(totalCount - offset, 0, pageSize);
            var hasNext = offset + pageSize < totalCount;
            if (hits.Length != expectedCount || (searchResponse.Next is not null) != hasNext ||
                (hasNext && string.IsNullOrWhiteSpace(searchResponse.Next)) ||
                hits.Any(hit => hit is null || hit.Id <= 0 || string.IsNullOrWhiteSpace(hit.Slug) || string.IsNullOrWhiteSpace(hit.Name)))
            {
                return Result.Fail("Invalid Beatport search response.");
            }

            return new Page<BeatportNamedDto>(
                hits,
                new PageInfo(pageSize, hits.Length, totalCount, searchResponse.Next, searchResponse.Previous));
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Result.Fail(Result.RequestTimeout("Beatport search timed out."));
        }
        catch (HttpRequestException)
        {
            return Result.Fail(Result.Transient("Beatport search request failed."));
        }
        catch (JsonException)
        {
            return Result.Fail("Beatport search response could not be read.");
        }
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

    private sealed record BeatportSearchResponse(
        [property: JsonPropertyName("artists")] BeatportNamedDto[]? Artists,
        [property: JsonPropertyName("labels")] BeatportNamedDto[]? Labels,
        [property: JsonPropertyName("results")] BeatportNamedDto[]? Results,
        [property: JsonPropertyName("count")] int? Count,
        [property: JsonPropertyName("next")] string? Next,
        [property: JsonPropertyName("previous")] string? Previous);

    private sealed record BeatportDetailedResponse(
        [property: JsonPropertyName("detail")] string? Detail);
}
