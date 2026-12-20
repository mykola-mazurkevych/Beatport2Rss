using System.ComponentModel;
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
    private static readonly string[] InvalidTypeMessages = ["Use artist or label."];

    public static async Task<IResult> ExecuteAsync(
        [FromQuery] string search,
        [FromQuery] [Description("Optional filter: artist or label, case-insensitive.")] string? type,
        [FromQuery] string? next,
        [FromServices] IMediator mediator,
        [FromServices] IDataProtectionProvider protectionProvider,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        SubscriptionType? subscriptionType;
        switch (type)
        {
            case null:
                subscriptionType = null;
                break;
            case string name when name.Equals(nameof(SubscriptionType.Artist), StringComparison.OrdinalIgnoreCase):
                subscriptionType = SubscriptionType.Artist;
                break;
            case string name when name.Equals(nameof(SubscriptionType.Label), StringComparison.OrdinalIgnoreCase):
                subscriptionType = SubscriptionType.Label;
                break;
            default:
                return new ValidationError("Invalid subscription type.")
                    .WithMetadata("type", InvalidTypeMessages)
                    .ToProblemDetails(context);
        }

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
            subscriptionType,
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
