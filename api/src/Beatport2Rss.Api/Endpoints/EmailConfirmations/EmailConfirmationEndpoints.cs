using System.Net.Mime;

using Asp.Versioning.Builder;

using Beatport2Rss.Api.Endpoints.EmailConfirmations.Actions;
using Beatport2Rss.Api.Endpoints.EmailConfirmations.Responses;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.EmailConfirmations;

internal static class EmailConfirmationEndpoints
{
    public const string Route = "/email-confirmations";
    public const string ResourceRoute = Route + "/{id}";

    extension(IEndpointRouteBuilder routeBuilder)
    {
        public IEndpointRouteBuilder BuildEmailConfirmationEndpoints(ApiVersionSet versionSet)
        {
            var groupBuilder = routeBuilder
                .MapGroup(Route)
                .WithApiVersionSet(versionSet)
                .HasApiVersion(ApiVersionsContainer.V1)
                .WithMetadata(new ProducesResponseTypeAttribute(typeof(ProblemDetails), StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson))
                .WithTags("Email Confirmations");

            groupBuilder
                .MapGet("/{id}", GetEmailConfirmationEndpointAction.ExecuteAsync)
                .WithName(EmailConfirmationEndpointNames.Get)
                .WithDescription("Get email confirmation by its id")
                .WithSummary("Get Details")
                .AllowAnonymous()
                .Produces<EmailConfirmationResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPut("/{id}", ConfirmEmailEndpointAction.ExecuteAsync)
                .WithName(EmailConfirmationEndpointNames.Confirm)
                .WithDescription("Confirm an email address")
                .WithSummary("Confirm Email")
                .AllowAnonymous()
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status409Conflict, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPost(string.Empty, CreateEmailConfirmationEndpointAction.ExecuteAsync)
                .RequireAuthorization()
                .WithName(EmailConfirmationEndpointNames.Create)
                .WithDescription("Request an email confirmation for the current user")
                .WithSummary("Request Confirmation")
                .Produces(StatusCodes.Status202Accepted)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            return routeBuilder;
        }
    }
}
