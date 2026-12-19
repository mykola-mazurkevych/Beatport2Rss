using Beatport2Rss.Common.Miscellaneous;
using Beatport2Rss.Common.Redis;
using Beatport2Rss.Web.Components;
using Beatport2Rss.Web.EmailConfirmations;
using Beatport2Rss.Web.Registration;
using Beatport2Rss.Web.Sessions;
using Beatport2Rss.Web.Tags;
using Beatport2Rss.Web.UserPlans;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;

var builder = WebApplication.CreateBuilder(args);

// Suppress only routine request diagnostics, which include confirmation URL paths.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);

builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);
builder.Services.AddBeatport2RssRedis(builder.Configuration);
var protection = builder.Services.AddDataProtection().SetApplicationName("Beatport2Rss.Web");
if (builder.Configuration["DataProtectionKeyPath"] is { Length: > 0 } keyPath)
{
    protection.PersistKeysToFileSystem(new DirectoryInfo(keyPath));
}

builder.Services.AddMiscellaneous();
builder.Services.AddSingleton<SessionTicketStore>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.SlidingExpiration = false;
        options.Events.OnRedirectToLogin = SessionCookieEvents.OnRedirectToLogin;
        options.Events.OnValidatePrincipal = SessionCookieEvents.OnValidatePrincipal;
    });
builder.Services.AddOptions<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme)
    .Configure<SessionTicketStore>((options, store) => options.SessionStore = store);
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents(options => options.DetailedErrors = false);
builder.Services.AddLocalization();
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.SetDefaultCulture("en")
        .AddSupportedCultures("en", "uk")
        .AddSupportedUICultures("en", "uk");
    options.RequestCultureProviders.Remove(
        options.RequestCultureProviders.OfType<AcceptLanguageHeaderRequestCultureProvider>().Single());
});

var apiBaseUrl = builder.Configuration["ApiBaseUrl"] ?? "http://localhost:5162";
if (!Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var apiAddress)
    || apiAddress.Scheme is not ("http" or "https")
    || apiAddress.UserInfo.Length != 0
    || apiAddress.Query.Length != 0
    || apiAddress.Fragment.Length != 0)
{
    throw new InvalidOperationException("ApiBaseUrl must be an absolute HTTP or HTTPS base URL without credentials, a query, or a fragment.");
}

builder.Services.AddHttpClient<SessionClient>(client =>
    {
        client.BaseAddress = new Uri($"{apiAddress.AbsoluteUri.TrimEnd('/')}/");
        client.Timeout = TimeSpan.FromSeconds(10);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
    })
    .RemoveAllLoggers();

builder.Services.AddHttpClient<EmailConfirmationClient>(client =>
    {
        client.BaseAddress = new Uri($"{apiAddress.AbsoluteUri.TrimEnd('/')}/");
        client.Timeout = TimeSpan.FromSeconds(10);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
    })
    .RemoveAllLoggers();

builder.Services.AddHttpClient<UserRegistrationClient>(client =>
    {
        client.BaseAddress = new Uri($"{apiAddress.AbsoluteUri.TrimEnd('/')}/");
        client.Timeout = TimeSpan.FromSeconds(10);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
    })
    .RemoveAllLoggers();

builder.Services.AddHttpClient<UserPlanClient>(client =>
    {
        client.BaseAddress = new Uri($"{apiAddress.AbsoluteUri.TrimEnd('/')}/");
        client.Timeout = TimeSpan.FromSeconds(10);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
    });

builder.Services.AddHttpClient<TagClient>(client =>
    {
        client.BaseAddress = new Uri($"{apiAddress.AbsoluteUri.TrimEnd('/')}/");
        client.Timeout = TimeSpan.FromSeconds(10);
    })
    .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
    })
    .RemoveAllLoggers();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);

    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.Use(async (context, next) =>
{
    var sensitive = context.Request.Path.StartsWithSegments("/login", StringComparison.OrdinalIgnoreCase)
        || context.Request.Path.StartsWithSegments("/logout", StringComparison.OrdinalIgnoreCase)
        || context.Request.Path.StartsWithSegments("/app", StringComparison.OrdinalIgnoreCase)
        || context.Request.Path.StartsWithSegments("/confirm-email", StringComparison.OrdinalIgnoreCase)
        || context.Request.Path.StartsWithSegments("/_blazor", StringComparison.OrdinalIgnoreCase);

    context.Response.OnStarting(() =>
    {
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        if (sensitive || context.User.Identity?.IsAuthenticated == true)
        {
            context.Response.Headers.CacheControl = "no-store";
        }

        return Task.CompletedTask;
    });

    try
    {
        await next(context);
    }
    catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
    {
        context.Abort();
    }
#pragma warning disable CA1031 // Avoid logging confirmation URL paths or exception data.
    catch (Exception exception) when (sensitive)
#pragma warning restore CA1031
    {
        ProgramLoggerMessages.SensitiveRequestFailed(
            app.Logger,
            exception.GetType().Name,
            context.TraceIdentifier);
        if (context.Response.HasStarted)
        {
            context.Abort();
            return;
        }

        await Results.Problem(statusCode: StatusCodes.Status500InternalServerError).ExecuteAsync(context);
    }
});
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
if (app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseRequestLocalization();
app.Use(async (context, next) =>
{
    var culture = context.Features.Get<IRequestCultureFeature>();
    if (culture?.Provider is QueryStringRequestCultureProvider)
    {
        context.Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(culture.RequestCulture),
            new CookieOptions
            {
                HttpOnly = true,
                Secure = context.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                MaxAge = TimeSpan.FromDays(365),
            });
    }

    await next(context);
});

app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapPost("/logout", async (HttpContext context, IAntiforgery antiforgery, SessionClient client) =>
{
    if (!await antiforgery.IsRequestValidAsync(context))
    {
        return Results.BadRequest();
    }

    var authentication = await context.AuthenticateAsync();
    await context.SignOutAsync();
    if (authentication.Properties?.Items["access_token"] is { } token)
    {
        var deletion = await client.DeleteAsync(token, CancellationToken.None);
        if (deletion.IsRejected && authentication.Properties.Items["refresh_token"] is { } refreshToken)
        {
            // An expired access token may need renewal for remote revocation, after local sign-out.
            var renewal = await client.RefreshAsync(token, refreshToken, authentication.Properties.Items["rotation_id"]!, CancellationToken.None);
            if (renewal.Tokens is { } tokens)
            {
                await client.DeleteAsync(tokens.AccessToken, CancellationToken.None);
            }
        }
    }

    return Results.LocalRedirect("/");
});

app.MapHealthChecks("/health");
app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();

internal static partial class ProgramLoggerMessages
{
    [LoggerMessage(Level = LogLevel.Error, Message = "Sensitive web request failed ({ExceptionType}); trace {TraceId}.")]
    public static partial void SensitiveRequestFailed(ILogger logger, string exceptionType, string traceId);
}
