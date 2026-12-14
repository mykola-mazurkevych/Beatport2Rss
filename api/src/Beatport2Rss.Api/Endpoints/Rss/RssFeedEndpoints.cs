using System.Net.Mime;

using Beatport2Rss.Api.Constants;
using Beatport2Rss.Api.Endpoints.Rss.Handlers;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Rss;

internal static class RssFeedEndpoints
{
    extension(IEndpointRouteBuilder routeBuilder)
    {
        public IEndpointRouteBuilder BuildRssFeedEndpoints()
        {
            routeBuilder
                .MapGet("/feeds/{slug}/rss", GetRssFeedEndpointHandler.Handle)
                .AllowAnonymous()
                .WithName(RssFeedEndpointNames.Get)
                .WithTags("RSS")
                .WithDescription("Get the RSS document for a feed")
                .WithSummary("Get RSS Feed")
                .Produces<string>(StatusCodes.Status200OK, contentType: MediaTypes.Rss)
                .Produces(StatusCodes.Status304NotModified)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            return routeBuilder;
        }
    }
}
