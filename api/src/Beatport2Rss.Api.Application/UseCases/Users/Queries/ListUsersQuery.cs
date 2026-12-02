using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Querying.Paging;
using Beatport2Rss.Api.Application.Querying.Paging;
using Beatport2Rss.Api.Application.ReadModels.Users;
using Beatport2Rss.Common.Domain.Common;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.Validation.Extensions;
using FluentResults;
using FluentValidation;
using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Users.Queries;

public sealed record ListUsersQuery(string? Email, Pagination Pagination) :
    IQuery<Result<Page<UserPaginableReadModel>>>, IRequireValidation;

internal sealed class ListUsersQueryValidator : AbstractValidator<ListUsersQuery>
{
    public ListUsersQueryValidator(ICursorEncoder cursorEncoder)
    {
        When(query => !string.IsNullOrEmpty(query.Email), () =>
            RuleFor(query => query.Email).IsEmailAddress());
        RuleFor(query => query.Pagination.Size).InclusiveBetween(1, 100).When(query => query.Pagination.Size.HasValue);
        RuleFor(query => query.Pagination.Next).Must(value => cursorEncoder.TryDecode<UserId>(value, out _));
        RuleFor(query => query.Pagination.Previous).Must(value => cursorEncoder.TryDecode<UserId>(value, out _));
        RuleFor(query => query.Pagination).Must(value => string.IsNullOrEmpty(value.Next) || string.IsNullOrEmpty(value.Previous));
    }
}

internal sealed class ListUsersQueryHandler(IUserQueryRepository users, IPageBuilder pageBuilder) :
    IQueryHandler<ListUsersQuery, Result<Page<UserPaginableReadModel>>>
{
    public async ValueTask<Result<Page<UserPaginableReadModel>>> Handle(ListUsersQuery query, CancellationToken cancellationToken)
    {
        var email = string.IsNullOrEmpty(query.Email) ? (EmailAddress?)null : EmailAddress.Create(query.Email);
        return await pageBuilder.BuildAsync<UserPaginableReadModel, UserId>(
            users.GetUsersAsQueryable(email), query.Pagination, cancellationToken);
    }
}
