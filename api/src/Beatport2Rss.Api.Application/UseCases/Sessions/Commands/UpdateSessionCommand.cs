using Beatport2Rss.Api.Application.Dtos.Sessions;
using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Services.Security;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.Miscellaneous.Interfaces;
using Beatport2Rss.Common.Validation.Extensions;

using FluentResults;

using FluentValidation;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Sessions.Commands;

public sealed record UpdateSessionCommand(
    SessionId SessionId,
    string? RefreshToken,
    Guid? RotationId = null) :
    ICommand<Result<SessionDto>>, IRequireValidation;

internal sealed class UpdateSessionCommandValidator :
    AbstractValidator<UpdateSessionCommand>
{
    public UpdateSessionCommandValidator()
    {
        RuleFor(c => c.RefreshToken).IsRefreshToken();
    }
}

internal sealed class UpdateSessionCommandHandler(
    IClock clock,
    IAccessTokenService accessTokenService,
    IRefreshTokenService refreshTokenService,
    ISessionCommandRepository sessionCommandRepository,
    IUserQueryRepository userQueryRepository,
    IUnitOfWork unitOfWork) :
    ICommandHandler<UpdateSessionCommand, Result<SessionDto>>
{
    public async ValueTask<Result<SessionDto>> Handle(
        UpdateSessionCommand command,
        CancellationToken cancellationToken = default)
    {
        var session = await sessionCommandRepository.LoadAsync(command.SessionId, cancellationToken);
        var userAuthDetails = await userQueryRepository.LoadUserAuthDetailsAsync(session.UserId, cancellationToken);

        var refreshToken = RefreshToken.Create(command.RefreshToken);
        var refreshTokenHash = refreshTokenService.Hash(refreshToken);

        var (newRefreshToken, expiresAt) = command.RotationId is { } rotationId
            ? refreshTokenService.Rotate(command.SessionId, refreshToken, rotationId)
            : refreshTokenService.Generate();
        var nextHash = refreshTokenService.Hash(newRefreshToken);
        var retry = command.RotationId.HasValue && nextHash == session.RefreshTokenHash;

        if (session.RefreshTokenExpiresAt < clock.UtcNow || (!retry && refreshTokenHash != session.RefreshTokenHash))
        {
            sessionCommandRepository.Delete(session);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return Result.Unauthorized("The provided refresh token is invalid or has expired.");
        }

        (AccessToken accessToken, int expiresIn) = accessTokenService.Generate(userAuthDetails, command.SessionId);
        // A committed retry must not extend the refresh lifetime or rotate a second time.
        if (!retry)
        {
            session.Refresh(nextHash, expiresAt);
            sessionCommandRepository.Update(session);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new SessionDto(
            accessToken,
            accessToken.Type,
            expiresIn,
            newRefreshToken);
    }
}