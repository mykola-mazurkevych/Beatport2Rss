using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.Validation.Extensions;

using FluentResults;

using FluentValidation;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Users.Commands;

public sealed record UpdateUserStatusCommand(
    UserId UserId,
    bool IsActive,
    string EmailAddress) :
    ICommand<Result>, IRequireValidation;

internal sealed class UpdateUserStatusCommandValidator :
    AbstractValidator<UpdateUserStatusCommand>
{
    public UpdateUserStatusCommandValidator()
    {
        RuleFor(c => c.EmailAddress).IsEmailAddress();
    }
}

internal sealed class UpdateUserStatusCommandHandler(
    IUserCommandRepository userCommandRepository,
    IUnitOfWork unitOfWork,
    ISessionCommandRepository sessions,
    IDatabaseTransaction transaction) :
    ICommandHandler<UpdateUserStatusCommand, Result>
{
    public async ValueTask<Result> Handle(UpdateUserStatusCommand command, CancellationToken cancellationToken) =>
        command.IsActive
            ? await UpdateAsync(command, cancellationToken)
            : await transaction.ExecuteAsync(() => UpdateAsync(command, cancellationToken), cancellationToken);

    private async Task<Result> UpdateAsync(
        UpdateUserStatusCommand command,
        CancellationToken cancellationToken)
    {
        var user = command.IsActive
            ? await userCommandRepository.FindAsync(command.UserId, cancellationToken)
            : await userCommandRepository.FindForUpdateAsync(command.UserId, cancellationToken);
        if (user is null)
        {
            return Result.NotFound("User not found");
        }

        var emailAddress = EmailAddress.Create(command.EmailAddress);
        if (user.EmailAddress != emailAddress)
        {
            return Result.Unprocessable("User status cannot be upated: email address mismatch");
        }

        if (user.IsActive == command.IsActive)
        {
            return Result.Unprocessable("User status cannot be upated: status already updated");
        }

        user.UpdateStatus(command.IsActive);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (!command.IsActive)
        {
            await sessions.DeleteAsync(session => session.UserId == user.Id && session.AbsoluteExpiresAt != null, cancellationToken);
        }

        //// TODO: send integration event about user status change?

        return Result.Ok();
    }
}
