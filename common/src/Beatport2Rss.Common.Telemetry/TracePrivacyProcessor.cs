using System.Collections.Frozen;
using System.Diagnostics;

using Microsoft.AspNetCore.Http;

using OpenTelemetry;

namespace Beatport2Rss.Common.Telemetry;

internal sealed class TracePrivacyProcessor : BaseProcessor<Activity>
{
    private const string ConfirmationRoute = "beatport2rss.confirmation_route";
    private const string HttpRoute = "http.route";
    private const string HttpMethod = "http.request.method";
    private const string EmailConfirmationResourceRoute = "/email-confirmations/{id}";

    private static readonly FrozenSet<string> AllowedHttpTags = new[]
    {
        HttpMethod,
        "http.response.status_code",
        "network.protocol.version",
        "server.address",
        "server.port",
        "url.scheme",
        "error.type",
        "rpc.system",
        "rpc.service",
        "rpc.method",
        "rpc.grpc.status_code",
    }.ToFrozenSet(StringComparer.Ordinal);

    public override void OnEnd(Activity data)
    {
        ArgumentNullException.ThrowIfNull(data);

        if (data.Source.Name is "Microsoft.AspNetCore" or "System.Net.Http")
        {
            SanitizeHttpSpan(data);
        }

        foreach (var tag in data.TagObjects)
        {
            if (IsSensitiveTag(tag.Key))
            {
                data.SetTag(tag.Key, null);
            }
        }

        data.SetStatus(data.Status);

        // Activity events are immutable. Exclude spans that contain exception details.
        if (data.Events.Any(static entry => entry.Name is "exception" or "error" || entry.Tags.Any(static tag => IsSensitiveTag(tag.Key))))
        {
            data.ActivityTraceFlags &= ~ActivityTraceFlags.Recorded;
        }
    }

    internal static void SetConfirmationRoute(Activity activity, PathString path)
    {
        if (path.StartsWithSegments("/confirm-email", StringComparison.OrdinalIgnoreCase))
        {
            activity.SetTag(ConfirmationRoute, "/confirm-email/{id}");
        }
        else if (path.StartsWithSegments("/email-confirmations", StringComparison.OrdinalIgnoreCase, out var remainder))
        {
            activity.SetTag(ConfirmationRoute, remainder.HasValue ? EmailConfirmationResourceRoute : "/email-confirmations");
        }
    }

    internal static void SetEmailConfirmationRoute(Activity activity) =>
        activity.SetTag(ConfirmationRoute, EmailConfirmationResourceRoute);

    private static bool IsSensitiveTag(string key) =>
        key is "exception.message" or "exception.stacktrace" or "error.message";

    private static void SanitizeHttpSpan(Activity activity)
    {
        var route = activity.GetTagItem(ConfirmationRoute) as string ?? activity.GetTagItem(HttpRoute) as string;
        var method = activity.GetTagItem(HttpMethod) as string ?? "HTTP";

        foreach (var tag in activity.TagObjects)
        {
            if (!AllowedHttpTags.Contains(tag.Key))
            {
                activity.SetTag(tag.Key, null);
            }
        }

        activity.SetTag(HttpRoute, route);
        activity.DisplayName = route is null ? method : method + " " + route;
    }
}
