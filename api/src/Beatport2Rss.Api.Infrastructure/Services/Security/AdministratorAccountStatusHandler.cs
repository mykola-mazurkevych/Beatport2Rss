using System.Security.Claims;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;

namespace Beatport2Rss.Api.Infrastructure.Services.Security;

internal sealed class AdministratorAccountStatusRequirement : IAuthorizationRequirement;

internal sealed class AdministratorAccountStatusHandler(IUserCommandRepository users) :
    AuthorizationHandler<AdministratorAccountStatusRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, AdministratorAccountStatusRequirement requirement)
    {
        if (context.User.Identity?.IsAuthenticated != true ||
            !context.User.HasClaim("administrator", "true") ||
            !UserId.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), null, out var userId))
        {
            return;
        }

        var cancellationToken = (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;
        var user = await users.FindAsync(userId, cancellationToken);
        if (user?.Status is UserStatus.Pending or UserStatus.Active)
        {
            context.Succeed(requirement);
        }
    }
}
