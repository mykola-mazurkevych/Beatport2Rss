using System.Net.Mime;

using Asp.Versioning.Builder;

using Beatport2Rss.Api.Application.UseCases.Sessions.Queries;
using Beatport2Rss.Api.Endpoints.Sessions.Filters;
using Beatport2Rss.Api.Endpoints.Sessions.Handlers;
using Beatport2Rss.Api.Endpoints.Sessions.Requests;
using Beatport2Rss.Api.Endpoints.Sessions.Responses;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Api.Infrastructure.Options;
using Beatport2Rss.Api.Transformers;

using Mediator;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Sessions;

internal static class SessionEndpoints
{
    extension(IEndpointRouteBuilder routeBuilder)
    {
        public IEndpointRouteBuilder BuildSessionEndpoints(ApiVersionSet versionSet)
        {
            var groupBuilder = routeBuilder
                .MapGroup("/sessions")
                .RequireAuthorization()
                .WithApiVersionSet(versionSet)
                .HasApiVersion(ApiVersionsContainer.V1)
                .WithMetadata(new ProducesResponseTypeAttribute(typeof(ProblemDetails), StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson))
                .WithTags("Sessions");

            //// groupBuilder.MapGet("", ...); // Get sessions for curent user. Think if it's needed to see all sessions (for admin?) (should be moved to user/current/sessions maybe?)

            groupBuilder
                .MapPost(string.Empty, CreateSessionEndpointHandler.Handle)
                .AllowAnonymous()
                .WithName(SessionEndpointNames.Create)
                .WithDescription("Create a new user session")
                .WithSummary("Log In")
                .AddOpenApiOperationTransformer(ResponseHeadersOperationTransformer.CreatedLocation)
                .Accepts<CreateSessionRequest>(MediaTypeNames.Application.Json)
                .Produces<SessionResponse>(StatusCodes.Status201Created, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapGet("/current", GetCurrentSessionEndpointHandler.Handle)
                .WithName(SessionEndpointNames.GetCurrent)
                .WithDescription("Get current session details")
                .WithSummary("Get Details")
                .Produces<GetSessionResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPut("/current", UpdateCurrentSessionEndpointHandler.Handle)
                .RequireAuthorization(policy => policy.AddAuthenticationSchemes(JwtOptions.RefreshScheme).RequireAuthenticatedUser())
                .WithName(SessionEndpointNames.UpdateCurrent)
                .WithDescription("Update current user session")
                .WithSummary("Refresh Access Token")
                .Accepts<UpdateSessionRequest>(MediaTypeNames.Application.Json)
                .Produces<SessionResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPut("/current/activity", RecordSessionActivityEndpointHandler.Handle)
                .AddEndpointFilter<RequireWebSessionActivityKeyFilter>()
                .WithName(SessionEndpointNames.RecordActivity)
                .WithSummary("Record Session Activity")
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status503ServiceUnavailable, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapDelete("/current", DeleteCurrentSessionEndpointHandler.Handle)
                .WithName(SessionEndpointNames.DeleteCurrent)
                .WithDescription("Delete current user session")
                .WithSummary("Log Out")
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapDelete("/{id}", DeleteSessionEndpointHandler.Handle)
                .WithName(SessionEndpointNames.DeleteById)
                .WithDescription("Delete a user session by its id (log out from a session)")
                .WithSummary("Delete")
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapDelete(string.Empty, DeleteAllSessionsEndpointHandler.Handle)
                .WithName(SessionEndpointNames.DeleteAll)
                .WithDescription("Delete all user sessions (log out from all sessions)")
                .WithSummary("Delete All")
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            return routeBuilder;
        }
    }
}
