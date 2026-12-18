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
    Guid RotationId) :
    ICommand<Result<SessionDto>>, IRequireValidation;

internal sealed class UpdateSessionCommandValidator :
    AbstractValidator<UpdateSessionCommand>
{
    public UpdateSessionCommandValidator()
    {
        RuleFor(c => c.RefreshToken).IsRefreshToken();
        RuleFor(c => c.RotationId).NotEmpty();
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
    public async ValueTask<Result<SessionDto>> Handle(UpdateSessionCommand command, CancellationToken cancellationToken = default) =>
        await SessionConcurrency.RetryAsync(() => ExecuteAsync(command, cancellationToken), cancellationToken);

    private async Task<Result<SessionDto>> ExecuteAsync(UpdateSessionCommand command, CancellationToken cancellationToken)
    {
        var session = await sessionCommandRepository.FindAsync(command.SessionId, cancellationToken);
        if (session is null)
        {
            return Result.Unauthorized("The session is invalid or has expired.");
        }

        var userAuthDetails = await userQueryRepository.LoadUserAuthDetailsAsync(session.UserId, cancellationToken);

        var refreshToken = RefreshToken.Create(command.RefreshToken);
        var refreshTokenHash = refreshTokenService.Hash(refreshToken);

        (RefreshToken newRefreshToken, DateTimeOffset expiresAt) = refreshTokenService.Rotate(command.SessionId, refreshToken, command.RotationId);
        var nextHash = refreshTokenService.Hash(newRefreshToken);
        var retry = nextHash == session.RefreshTokenHash;

        var now = clock.UtcNow;
        if (session.AbsoluteExpiresAt <= now || session.RefreshTokenExpiresAt <= now || (!retry && refreshTokenHash != session.RefreshTokenHash))
        {
            sessionCommandRepository.Delete(session);
            await unitOfWork.SaveChangesAsync(cancellationToken);

            return Result.Unauthorized("The provided refresh token is invalid or has expired.");
        }

        (AccessToken accessToken, int expiresIn) = accessTokenService.Generate(userAuthDetails, command.SessionId);
        if (!retry)
        {
            session.Refresh(nextHash, expiresAt);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new SessionDto(
            accessToken,
            accessToken.Type,
            expiresIn,
            newRefreshToken);
    }
}
