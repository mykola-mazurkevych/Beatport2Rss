using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Api.Infrastructure.Persistence.QueryModels;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Repositories;
using Beatport2Rss.Api.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Beatport2Rss.Api.Infrastructure.Persistence.Repositories;

internal sealed class UserQueryRepository(
    IQueryable<UserQueryModel> userQueryModels,
    DbSet<User> users) :
    QueryRepository<UserQueryModel, UserId>(userQueryModels),
    IUserQueryRepository
{
    public IQueryable<UserPaginableReadModel> GetUsersAsQueryable(EmailAddress? emailAddress)
    {
        var query = users.AsNoTracking().AsQueryable();
        if (emailAddress.HasValue)
        {
            var value = emailAddress.Value.Value;
            var pattern = value.Replace("\\", "\\\\", StringComparison.Ordinal)
                .Replace("%", "\\%", StringComparison.Ordinal)
                .Replace("_", "\\_", StringComparison.Ordinal);
            query = users.FromSql($"""
                SELECT * FROM "api"."Users"
                WHERE "EmailAddress" ILIKE {pattern} ESCAPE '\'
                """).AsNoTracking();
        }

        return query.Select(user => new UserPaginableReadModel
        {
            Id = user.Id,
            CreatedAt = user.CreatedAt,
            EmailAddress = user.EmailAddress,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Status = user.Status,
            UserPlanId = user.UserPlanId,
        });
    }

    public async Task<UserDetailsReadModel> LoadUserDetailsAsync(
        UserId userId,
        CancellationToken cancellationToken = default) =>
        await LoadAsync(
            userQueryModel => userQueryModel.Id == userId,
            userQueryModel => new UserDetailsReadModel(
                userQueryModel.EmailAddress,
                userQueryModel.FirstName,
                userQueryModel.LastName,
                userQueryModel.IsActive,
                userQueryModel.FeedsCount,
                userQueryModel.TagsCount),
            cancellationToken);

    public async Task<UserAuthDetailsReadModel> LoadUserAuthDetailsAsync(
        UserId userId,
        CancellationToken cancellationToken = default) =>
        await LoadAsync(
            userQueryModel => userQueryModel.Id == userId,
            userQueryModel => new UserAuthDetailsReadModel(
                userQueryModel.Id,
                userQueryModel.EmailAddress,
                userQueryModel.PasswordHash,
                userQueryModel.FirstName,
                userQueryModel.LastName),
            cancellationToken);

    public async Task<UserStatusDetailsReadModel> LoadUserStatusDetailsAsync(
        UserId userId,
        CancellationToken cancellationToken = default) =>
        await LoadAsync(
            userQueryModel => userQueryModel.Id == userId,
            userQueryModel => new UserStatusDetailsReadModel(userQueryModel.Status),
            cancellationToken);

    public async Task<UserAuthDetailsReadModel?> FindUserAuthDetailsAsync(
        EmailAddress emailAddress,
        CancellationToken cancellationToken = default) =>
        await FindAsync(
            userQueryModel => userQueryModel.EmailAddress == emailAddress,
            userQueryModel => new UserAuthDetailsReadModel(
                userQueryModel.Id,
                userQueryModel.EmailAddress,
                userQueryModel.PasswordHash,
                userQueryModel.FirstName,
                userQueryModel.LastName),
            cancellationToken);
}