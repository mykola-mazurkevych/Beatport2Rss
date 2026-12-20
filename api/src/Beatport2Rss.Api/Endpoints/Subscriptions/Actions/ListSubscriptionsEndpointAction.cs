using System.Security.Cryptography;

using Beatport2Rss.Api.Application.UseCases.Subscriptions.Queries;
using Beatport2Rss.Api.Constants;
using Beatport2Rss.Api.Extensions;
using Beatport2Rss.Common.Domain.Subscriptions;
using Beatport2Rss.Common.FluentResults.Errors;

using Mediator;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;

namespace Beatport2Rss.Api.Endpoints.Subscriptions.Actions;

internal static class ListSubscriptionsEndpointAction
{
    private static readonly string[] InvalidCursorMessages = ["Use a cursor returned by the subscriptions endpoint."];

    public static async Task<IResult> ExecuteAsync(
        [FromQuery] string search,
        [FromQuery] SubscriptionType? type,
        [FromQuery] string? next,
        [FromServices] IMediator mediator,
        [FromServices] IDataProtectionProvider protectionProvider,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var protector = protectionProvider.CreateProtector("SubscriptionSearchCursor");
        string? cursor;
        try
        {
            cursor = next is null ? null : protector.Unprotect(next);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return new ValidationError("Invalid search cursor.")
                .WithMetadata("next", InvalidCursorMessages)
                .ToProblemDetails(context);
        }

        var query = new ListSubscriptionsQuery(
            context.User.Id,
            search,
            type,
            cursor);
        var result = await mediator.Send(query, cancellationToken);
        return result.ToAspNetCoreResult(
            page =>
            {
                if (page.Next is not null)
                {
                    context.Response.Headers[ResponseHeaderNames.PageNext] = protector.Protect(page.Next);
                }

                return Results.Ok(page.Items);
            },
            context);
    }
}
