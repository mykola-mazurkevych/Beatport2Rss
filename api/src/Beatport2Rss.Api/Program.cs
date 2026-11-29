using Asp.Versioning;

using Beatport2Rss.Api;
using Beatport2Rss.Api.Application;
using Beatport2Rss.Api.Constants;
using Beatport2Rss.Api.Endpoints.EmailConfirmations;
using Beatport2Rss.Api.Endpoints.Feeds;
using Beatport2Rss.Api.Endpoints.Rss;
using Beatport2Rss.Api.Endpoints.Sessions;
using Beatport2Rss.Api.Endpoints.Subscriptions;
using Beatport2Rss.Api.Endpoints.Tags;
using Beatport2Rss.Api.Endpoints.Users;
using Beatport2Rss.Api.Infrastructure;
using Beatport2Rss.Api.Middlewares;
using Beatport2Rss.Api.Middlewares.EmailConfirmations;
using Beatport2Rss.Api.Transformers;
using Beatport2Rss.Api.Jobs;

using Microsoft.AspNetCore.HttpOverrides;

using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// Request start/finish diagnostics include the raw path, which can contain a confirmation capability.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.None);

builder.Services
    .AddApplication(builder.Configuration)
    .AddInfrastructure(builder.Configuration)
    .AddJobs(builder.Configuration)
    .AddProblemDetails(options => options.CustomizeProblemDetails = context => context.ProblemDetails.Extensions[ResponseExtensionNames.TraceId] = context.HttpContext.TraceIdentifier)
    .AddApiVersioning(options =>
    {
        options.DefaultApiVersion = ApiVersionsContainer.Default;
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
        options.ApiVersionReader = new HeaderApiVersionReader(ResponseHeaderNames.ApiVersion);
    })
    .AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'VVV";
        options.SubstituteApiVersionInUrl = false;
    })
    .AddOpenApi(options => options.Document.AddDocumentTransformer<BearerSecuritySchemeTransformer>());

var app = builder.Build();

app.UseForwardedHeaders(new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto });

app
    .UseAuthentication()
    .UseAuthorization();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().WithDocumentPerVersion();
    app.MapScalarApiReference(options =>
    {
        options.Title = "Beatport2Rss API Reference";
        options.DefaultHttpClient = new KeyValuePair<ScalarTarget, ScalarClient>(ScalarTarget.CSharp, ScalarClient.HttpClient);
        options.AddPreferredSecuritySchemes("Bearer");
        options.PersistentAuthentication = true;
    });
    app.UseDeveloperExceptionPage();
}

app
    .UseExceptionHandler()
    .UseMiddleware<EmailConfirmationPrivacyMiddleware>()
    .UseHttpsRedirection()
    .UseTraceIdMiddleware()
    .UseHealthCheckMiddleware();

var versionSet = app.NewApiVersionSet()
    .HasApiVersion(ApiVersionsContainer.V1)
    ////.HasApiVersion(ApiVersionsContainer.V2)
    .ReportApiVersions()
    .Build();

app
    .BuildEmailConfirmationEndpoints(versionSet)
    .BuildFeedEndpoints(versionSet)
    .BuildRssFeedEndpoints()
    .BuildSessionEndpoints(versionSet)
    .BuildSubscriptionEndpoints(versionSet)
    .BuildTagEndpoints(versionSet)
    .BuildUserEndpoints(versionSet);

app.MapGet("", () => "Hello, Beatport2Rss!");

app.Run();