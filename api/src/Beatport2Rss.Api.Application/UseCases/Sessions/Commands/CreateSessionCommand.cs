using Beatport2Rss.Api.Application.Dtos.Sessions;
using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Services.Security;
using Beatport2Rss.Api.Application.Options;
using Beatport2Rss.Api.Domain.Sessions;
using Beatport2Rss.Api.Domain.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.Miscellaneous.Interfaces;
using Beatport2Rss.Common.Validation.Extensions;

using FluentResults;

using FluentValidation;

using Mediator;

using Microsoft.Extensions.Options;

namespace Beatport2Rss.Api.Application.UseCases.Sessions.Commands;

public sealed record CreateSessionCommand(
    string? EmailAddress,
    string? Password,
    string? UserAgent,
    string? IpAddress,
    bool RememberMe) :
    ICommand<Result<SessionDto>>, IRequireValidation;

internal sealed class CreateSessionCommandValidator :
    AbstractValidator<CreateSessionCommand>
{
    public CreateSessionCommandValidator()
    {
        RuleFor(c => c.EmailAddress).IsEmailAddress();
        RuleFor(c => c.Password).IsPassword();
        RuleFor(c => c.UserAgent).IsUserAgent();
        RuleFor(c => c.IpAddress).IsIpAddress();
    }
}

internal sealed class CreateSessionCommandHandler(
    IAccessTokenService accessTokenService,
    IClock clock,
    IRefreshTokenService refreshTokenService,
    IPasswordHasher passwordHasher,
    ISessionCommandRepository sessionCommandRepository,
    IUserQueryRepository userQueryRepository,
    IUnitOfWork unitOfWork,
    IOptions<PersistentSessionOptions> persistentSessionOptions) :
    ICommandHandler<CreateSessionCommand, Result<SessionDto>>
{
    public async ValueTask<Result<SessionDto>> Handle(
        CreateSessionCommand command,
        CancellationToken cancellationToken = default)
    {
        var emailAddress = EmailAddress.Create(command.EmailAddress);
        var password = Password.Create(command.Password);
        var userAuthDetails = await userQueryRepository.FindUserAuthDetailsAsync(emailAddress, cancellationToken);

        if (userAuthDetails is null || !passwordHasher.Verify(password, userAuthDetails.PasswordHash))
        {
            return Result.Unauthorized("The provided email address or password is incorrect.");
        }

        var sessionId = SessionId.Create(Guid.CreateVersion7());
        (AccessToken accessToken, int expiresIn) = accessTokenService.Generate(userAuthDetails, sessionId);
        (RefreshToken refreshToken, DateTimeOffset expiresAt) = refreshTokenService.Generate();
        var refreshTokenHash = refreshTokenService.Hash(refreshToken);
        var createdAt = clock.UtcNow;
        var options = persistentSessionOptions.Value;
        var policy = command.RememberMe
            ? new PersistentSessionPolicy(options.IdleTimeoutInDays, createdAt.AddDays(options.AbsoluteLifetimeInDays))
            : null;

        var session = Session.Create(
            sessionId,
            createdAt,
            userAuthDetails.Id,
            refreshTokenHash,
            expiresAt,
            command.UserAgent,
            command.IpAddress,
            policy?.AbsoluteExpiresAt,
            policy?.IdleTimeoutInDays);

        await sessionCommandRepository.AddAsync(session, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new SessionDto(
            accessToken,
            accessToken.Type,
            expiresIn,
            refreshToken,
            policy);
    }
}
