using System.Text.Json;

namespace Beatport2Rss.Web.UserPlans;

internal sealed class UserPlanClient(HttpClient httpClient)
{
    public async Task<IReadOnlyList<UserPlan>> ListAsync(CancellationToken cancellationToken)
    {
        var plans = new List<UserPlan>();
        var seenCursors = new HashSet<string>(StringComparer.Ordinal);
        string? next = null;
        do
        {
            var path = next is null ? "user-plans" : $"user-plans?next={Uri.EscapeDataString(next)}";
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("Api-Version", "1.0");
            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();
            var page = await response.Content.ReadFromJsonAsync<UserPlan[]>(cancellationToken)
                ?? throw new JsonException("The user plans response was null.");
            plans.AddRange(page);

            next = null;
            if (response.Headers.TryGetValues("X-Page-Next", out var values))
            {
                var cursors = values.ToArray();
                if (page.Length == 0 || cursors.Length != 1 || string.IsNullOrWhiteSpace(cursors[0]) || !seenCursors.Add(cursors[0]))
                {
                    throw new HttpRequestException("The user plans response contained an invalid or repeated next cursor.");
                }

                next = cursors[0];
            }
        }
        while (next is not null);

        return plans;
    }
}

internal sealed record UserPlan
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required int? MaxFeedsPerUser { get; init; }
    public required int? MaxSubscriptionsPerFeed { get; init; }
}

internal static partial class UserPlanLog
{
    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not load user plans.")]
    public static partial void LoadFailed(ILogger logger, Exception exception);
}
