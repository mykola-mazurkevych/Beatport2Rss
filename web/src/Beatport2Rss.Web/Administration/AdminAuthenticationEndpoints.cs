using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;

namespace Beatport2Rss.Web.Administration;

internal static class AdminAuthenticationEndpoints
{
    public static void MapAdminAuthentication(this WebApplication app)
    {
        app.MapPost("/auth/login", async (HttpContext context, IAntiforgery antiforgery, AdminApiClient api, AdminSessionStore sessions) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context))
            {
                return Results.BadRequest();
            }

            var form = await context.Request.ReadFormAsync();
            var email = form["email"].ToString();
            var password = form["password"].ToString();
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                return Results.Redirect("/login?error=1");
            }

            try
            {
                var session = await api.LoginAsync(email, password, context.RequestAborted);
                if (session?.AccessToken is not { Length: > 0 } token || session.ExpiresIn <= 0)
                {
                    return Results.Redirect("/login?error=1");
                }

                // The API validates the JWT and administrator claim; the browser never supplies a claim.
                var (status, _) = await api.GetAsync<AdminPlan[]>("admin/user-plans", token, context.RequestAborted);
                if (status != HttpStatusCode.OK)
                {
                    return Results.Redirect("/login?error=1");
                }

                sessions.Remove(context);
                var id = sessions.Create(token, session.ExpiresIn);
                context.Response.Cookies.Append(AdminSessionStore.CookieName, id, new CookieOptions
                {
                    HttpOnly = true,
                    Secure = !app.Environment.IsDevelopment() || context.Request.IsHttps,
                    SameSite = SameSiteMode.Strict,
                    IsEssential = true,
                    MaxAge = TimeSpan.FromSeconds(Math.Min(session.ExpiresIn, 8 * 60 * 60)),
                    Path = "/"
                });
                return Results.Redirect("/admin");
            }
            catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException or JsonException)
            {
                return Results.Redirect("/login?error=1");
            }
        });

        app.MapPost("/auth/logout", async (HttpContext context, IAntiforgery antiforgery, AdminApiClient api, AdminSessionStore sessions) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context))
            {
                return Results.BadRequest();
            }

            var token = sessions.Get(context);
            sessions.Remove(context);
            context.Response.Cookies.Delete(AdminSessionStore.CookieName, new CookieOptions { Path = "/" });
            if (token is not null)
            {
                try
                {
                    await api.LogoutAsync(token, context.RequestAborted);
                }
                catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
                {
                }
            }

            return Results.Redirect("/login");
        });

        app.MapPost("/admin/assign", async (HttpContext context, IAntiforgery antiforgery, AdminApiClient api, AdminSessionStore sessions) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context))
            {
                return Results.BadRequest();
            }

            var token = sessions.Get(context);
            if (token is null)
            {
                return Results.Redirect("/login");
            }

            var form = await context.Request.ReadFormAsync();
            if (!Guid.TryParse(form["userId"], out var userId) || !Guid.TryParse(form["planId"], out var planId))
            {
                return Results.BadRequest();
            }

            var email = form["email"].ToString();
            var suffix = $"?email={Uri.EscapeDataString(email)}";
            try
            {
                var status = await api.AssignAsync(userId, planId, token, context.RequestAborted);
                if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    sessions.Remove(context);
                    return Results.Redirect("/login?error=1");
                }

                return Results.Redirect($"/admin{suffix}&result={(status == HttpStatusCode.NoContent ? "saved" : "error")}");
            }
            catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
            {
                return Results.Redirect($"/admin{suffix}&result=error");
            }
        });
    }
}
