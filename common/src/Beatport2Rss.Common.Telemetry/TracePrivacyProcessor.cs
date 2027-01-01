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
        if (data.Events.Any(static entry => entry.Name is "exception" or "error"
                || entry.Tags.Any(static tag => IsSensitiveTag(tag.Key))))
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

    private static bool IsSensitiveTag(string key) => key is "exception.message" or "exception.stacktrace" or "error.message";

    private static void SanitizeHttpSpan(Activity activity)
    {
        var route = activity.GetTagItem(ConfirmationRoute) as string ?? activity.GetTagItem(HttpRoute) as string;
        var method = activity.GetTagItem(HttpMethod) as string ?? "HTTP";

        foreach (var tag in activity.TagObjects)
        {
            if (tag.Key is not (HttpMethod or "http.response.status_code" or "network.protocol.version"
                or "server.address" or "server.port" or "url.scheme" or "error.type"
                or "rpc.system" or "rpc.service" or "rpc.method" or "rpc.grpc.status_code"))
            {
                activity.SetTag(tag.Key, null);
            }
        }

        activity.SetTag(HttpRoute, route);
        activity.DisplayName = route is null ? method : method + " " + route;
    }
}
