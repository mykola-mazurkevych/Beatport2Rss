using System.Net;
using System.Net.Http.Headers;

namespace Beatport2Rss.Web.Administration;

internal sealed class AdminApiClient(HttpClient client)
{
    public async Task<SessionResource?> LoginAsync(string email, string password, CancellationToken cancellationToken)
    {
        using var response = await client.PostAsJsonAsync("sessions", new { emailAddress = email, password }, cancellationToken);
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<SessionResource>(cancellationToken)
            : null;
    }

    public async Task<(HttpStatusCode Status, T? Value)> GetAsync<T>(string path, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, cancellationToken);
        var value = response.IsSuccessStatusCode ? await response.Content.ReadFromJsonAsync<T>(cancellationToken) : default;
        return (response.StatusCode, value);
    }

    public async Task<HttpStatusCode> AssignAsync(Guid userId, Guid planId, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"users/{userId:D}/plan");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = JsonContent.Create(new { userPlanId = planId });
        using var response = await client.SendAsync(request, cancellationToken);
        return response.StatusCode;
    }

    public async Task LogoutAsync(string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "sessions/current");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await client.SendAsync(request, cancellationToken);
    }
}

internal sealed record SessionResource(string? AccessToken, int ExpiresIn);
internal sealed record AdminUser(Guid Id, string EmailAddress, string FirstName, string LastName, string Status, Guid UserPlanId);
internal sealed record AdminPlan(Guid Id, string Name, int? MaxFeedsPerUser, int? MaxSubscriptionsPerFeed, bool IsHidden);
