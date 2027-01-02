using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

using Beatport2Rss.Common.Telemetry.Extensions;

namespace Beatport2Rss.Web.EmailConfirmations;

internal sealed class EmailConfirmationClient(HttpClient httpClient)
{
    public Task<ConfirmationState> GetStateAsync(Guid id) => SendAsync(HttpMethod.Get, id);

    public Task<ConfirmationState> ConfirmAsync(Guid id) => SendAsync(HttpMethod.Put, id);

    private async Task<ConfirmationState> SendAsync(HttpMethod method, Guid id)
    {
        using var request = new HttpRequestMessage(method, $"email-confirmations/{id:D}");
        request.MarkAsEmailConfirmationRequest();
        request.Headers.Add("Api-Version", "1.0");
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };
        if (method == HttpMethod.Put)
        {
            request.Content = JsonContent.Create(new { isConfirmed = true });
        }

        try
        {
            using var response = await httpClient.SendAsync(request);
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound)
            {
                return ConfirmationState.Invalid;
            }

            if (method == HttpMethod.Put && response.StatusCode == HttpStatusCode.NoContent)
            {
                return ConfirmationState.Confirmed;
            }

            if (method == HttpMethod.Get && response.StatusCode == HttpStatusCode.OK)
            {
                var resource = await response.Content.ReadFromJsonAsync<ConfirmationResource>();
                return (resource?.IsConfirmed, resource?.IsExpired) switch
                {
                    (true, _) => ConfirmationState.Confirmed,
                    (false, true) => ConfirmationState.Invalid,
                    (false, false) => ConfirmationState.Ready,
                    _ => ConfirmationState.Unavailable,
                };
            }
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException)
        {
            // Neither upstream error content nor exceptions containing the secret URL belong in the UI or logs.
        }

        return ConfirmationState.Unavailable;
    }

    private sealed record ConfirmationResource(bool? IsConfirmed, bool? IsExpired);
}
