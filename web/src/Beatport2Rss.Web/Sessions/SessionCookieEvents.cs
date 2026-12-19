using Beatport2Rss.Web.Application;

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
        if (!context.Request.Path.StartsWithSegments("/app", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var client = context.HttpContext.RequestServices.GetRequiredService<ISessionClient>();
        var result = await client.GetCurrentAsync(SessionTicketProperties.GetAccessToken(context.Properties)!, context.HttpContext.RequestAborted);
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
