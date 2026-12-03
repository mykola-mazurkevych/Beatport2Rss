using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Domain.UserPlans;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using FluentResults;
using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Users.Commands;

public sealed record UpdateUserPlanCommand(UserId UserId, Guid UserPlanId) : ICommand<Result>;

internal sealed class UpdateUserPlanCommandHandler(
    IUserCommandRepository users,
    IUserPlanQueryRepository plans,
    IUnitOfWork unitOfWork) : ICommandHandler<UpdateUserPlanCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateUserPlanCommand command, CancellationToken cancellationToken)
    {
        if (command.UserPlanId == Guid.Empty)
        {
            return Result.NotFound("User plan not found.");
        }

        var planId = UserPlanId.Create(command.UserPlanId);
        if (!await plans.ExistsAsync(planId, cancellationToken))
        {
            return Result.NotFound("User plan not found.");
        }

        var user = await users.FindAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return Result.NotFound("User not found.");
        }

        user.UpdatePlan(planId);
        users.Update(user);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Ok();
    }
}
