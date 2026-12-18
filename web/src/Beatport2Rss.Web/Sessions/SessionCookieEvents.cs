using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Localization;

namespace Beatport2Rss.Web.Sessions;

internal static class SessionCookieEvents
{
    private static readonly object UnavailableKey = new();

    public static void MarkUnavailable(HttpContext context) => context.Items[UnavailableKey] = true;

    public static Task OnRedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    {
        if (context.HttpContext.Items.ContainsKey(UnavailableKey))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            var text = context.HttpContext.RequestServices.GetRequiredService<IStringLocalizer<PublicPages>>();
            return context.Response.WriteAsync(text["LoginUnavailable"], context.HttpContext.RequestAborted);
        }

        var returnUrl = context.Request.Path + context.Request.QueryString;
        context.Response.Redirect("/login" + QueryString.Create("returnUrl", returnUrl));
        return Task.CompletedTask;
    }

    public static async Task OnValidatePrincipal(CookieValidatePrincipalContext context)
    {
        // The ticket store validates remembered sessions before recording activity.
        if (context.Properties.IsPersistent || !context.Request.Path.StartsWithSegments("/app", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var client = context.HttpContext.RequestServices.GetRequiredService<SessionClient>();
        var result = await client.GetCurrentAsync(context.Properties.Items["access_token"]!, context.HttpContext.RequestAborted);
        if (result.IsRejected)
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync();
        }
        else if (result.IsUnavailable)
        {
            context.RejectPrincipal();
            MarkUnavailable(context.HttpContext);
        }
    }
}
