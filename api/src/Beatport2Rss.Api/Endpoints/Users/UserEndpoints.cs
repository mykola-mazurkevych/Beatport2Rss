using System.Net.Mime;

using Asp.Versioning.Builder;

using Beatport2Rss.Api.Endpoints.Users.Actions;
using Beatport2Rss.Api.Endpoints.Users.Requests;
using Beatport2Rss.Api.Endpoints.Users.Responses;

using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Users;

internal static class UserEndpoints
{
    extension(IEndpointRouteBuilder routeBuilder)
    {
        public IEndpointRouteBuilder BuildUserEndpoints(ApiVersionSet versionSet)
        {
            var groupBuilder = routeBuilder
                .MapGroup("/users")
                .RequireAuthorization()
                .WithApiVersionSet(versionSet)
                .HasApiVersion(ApiVersionsContainer.V1)
                .WithMetadata(new ProducesResponseTypeAttribute(typeof(ProblemDetails), StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson))
                .WithTags("Users");

            ////groupBuilder.MapGet("", ...); // Load all users (for admin?)

            groupBuilder
                .MapPost(string.Empty, CreateUserEndpointAction.ExecuteAsync)
                .WithName(UserEndpointNames.Create)
                .WithDescription("Create a new user")
                .WithSummary("Create")
                .AllowAnonymous()
                .Accepts<CreateUserRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status201Created)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status409Conflict, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapGet("/current", GetCurrentUserEndpointAction.ExecuteAsync)
                .WithName(UserEndpointNames.GetCurrent)
                .WithDescription("Get current user details")
                .WithSummary("Get Details")
                .Produces<UserResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status403Forbidden, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPut("/current", UpdateCurrentUserEndpointAction.ExecuteAsync)
                .WithName(UserEndpointNames.UpdateCurrent)
                .WithDescription("Update current user")
                .WithSummary("Update")
                .Accepts<UpdateUserRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPut("/current/email-address", UpdateCurrentUserEmailAddressEndpointAction.ExecuteAsync)
                .WithName(UserEndpointNames.UpdateCurrentEmailAddress)
                .WithDescription("Update current user email address")
                .WithSummary("Update Email Address")
                .Accepts<UpdateUserEmailAddressRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status409Conflict, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            groupBuilder
                .MapPut("/current/password", UpdateCurrentUserPasswordEndpointAction.ExecuteAsync)
                .WithName(UserEndpointNames.UpdateCurrentPassword)
                .WithDescription("Update current user password")
                .WithSummary("Update Password")
                .Accepts<UpdateUserPasswordRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            // Temporary
            groupBuilder
                .MapPut("/current/status", UpdateCurrentUserStatusEndpointAction.ExecuteAsync)
                .WithName(UserEndpointNames.UpdateCurrentStatus)
                .WithDescription("Update current user status (temporary for testing)")
                .WithSummary("Update Status")
                .Accepts<UpdateUserStatusRequest>(MediaTypeNames.Application.Json)
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status400BadRequest, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status422UnprocessableEntity, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            //// groupBuilder.MapPut("/{id:guid}", ...); // Update user by id (by admin?)

            groupBuilder
                .MapDelete("/current", DeleteCurrentUserEndpointAction.ExecuteAsync)
                .WithName(UserEndpointNames.DeleteCurrent)
                .WithDescription("Delete current user")
                .WithSummary("Delete Current")
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            // TODO: think if needed
            groupBuilder
                .MapDelete("/{id}", DeleteUserEndpointAction.ExecuteAsync)
                .WithName(UserEndpointNames.Delete)
                .WithDescription("Delete a user by its id")
                .WithSummary("Delete")
                .RequireAuthorization(p => p.RequireRole("admin")) // TODO: implement
                .Produces(StatusCodes.Status204NoContent)
                .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.ProblemJson)
                .Produces(StatusCodes.Status403Forbidden)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound, MediaTypeNames.Application.ProblemJson)
                .Produces<ProblemDetails>(StatusCodes.Status500InternalServerError, MediaTypeNames.Application.ProblemJson);

            return routeBuilder;
        }
    }
}
