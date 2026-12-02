using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Services.Security;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.Validation.Extensions;

using FluentResults;

using FluentValidation;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Users.Commands;

public sealed record UpdateUserEmailAddressCommand(
    UserId UserId,
    string EmailAddress) :
    ICommand<Result>, IRequireUser;

internal sealed class UpdateUserEmailAddressCommandValidator :
    AbstractValidator<UpdateUserEmailAddressCommand>
{
    public UpdateUserEmailAddressCommandValidator()
    {
        RuleFor(s => s.EmailAddress).IsEmailAddress();
    }
}

internal sealed class UpdateUserEmailAddressCommandHandler(
    IUserCommandRepository userCommandRepository,
    IAdminIdentityService adminIdentityService,
    IUnitOfWork unitOfWork) :
    ICommandHandler<UpdateUserEmailAddressCommand, Result>
{
    public async ValueTask<Result> Handle(
        UpdateUserEmailAddressCommand command,
        CancellationToken cancellationToken)
    {
        var emailAddress = EmailAddress.Create(command.EmailAddress);

        var user = await userCommandRepository.LoadAsync(command.UserId, cancellationToken);

        if (user.EmailAddress == emailAddress)
        {
            return Result.Ok();
        }

        if (await adminIdentityService.IsAdministratorAsync(user.Id, cancellationToken))
        {
            return Result.Conflict("An administrator cannot change their email address.");
        }

        if (await userCommandRepository.ExistsExceptAsync(emailAddress, command.UserId, cancellationToken))
        {
            return Result.Conflict($"Email address '{emailAddress}' already taken.");
        }

        user.UpdateEmailAddress(emailAddress);
        ////user.UpdateStatus(false);

        userCommandRepository.Update(user);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result.Ok();
    }
}