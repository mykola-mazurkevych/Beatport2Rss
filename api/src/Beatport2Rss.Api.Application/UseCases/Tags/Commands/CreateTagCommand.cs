using Beatport2Rss.Api.Application.Dtos.Tags;
using Beatport2Rss.Api.Application.Interfaces.Messages;
using Beatport2Rss.Api.Application.Interfaces.Persistence.Repositories;
using Beatport2Rss.Api.Application.Interfaces.Services.Misc;
using Beatport2Rss.Api.Domain.Tags;
using Beatport2Rss.Common.Domain.Tags;
using Beatport2Rss.Common.Domain.Users;
using Beatport2Rss.Common.EntityFrameworkCore.Persistence.Interfaces;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.IntegrationEvents;
using Beatport2Rss.Common.IntegrationEvents.Tags;
using Beatport2Rss.Common.Miscellaneous.Interfaces;
using Beatport2Rss.Common.Validation.Extensions;

using FluentResults;

using FluentValidation;

using Mediator;

namespace Beatport2Rss.Api.Application.UseCases.Tags.Commands;

public sealed record CreateTagCommand(
    UserId UserId,
    string? Name) :
    ICommand<Result<TagDto>>, IRequireActiveUser, IRequireValidation;

internal sealed class CreateTagCommandValidator :
    AbstractValidator<CreateTagCommand>
{
    public CreateTagCommandValidator()
    {
        RuleFor(c => c.Name)
            .IsTagName();
    }
}

internal sealed class CreateTagCommandHandler(
    IClock clock,
    ISlugGenerator slugGenerator,
    ITagCommandRepository tagCommandRepository,
    IIntegrationEventOutbox integrationEventOutbox,
    IUnitOfWork unitOfWork) :
    ICommandHandler<CreateTagCommand, Result<TagDto>>
{
    public async ValueTask<Result<TagDto>> Handle(
        CreateTagCommand command,
        CancellationToken cancellationToken)
    {
        var tagId = TagId.Create(Guid.NewGuid());
        var tagName = TagName.Create(command.Name);
        var slug = slugGenerator.Generate(tagName.Value);

        if (await tagCommandRepository.ExistsAsync(command.UserId, tagName, cancellationToken))
        {
            return Result.Conflict($"Tag name '{tagName}' is already taken.");
        }

        var tag = Tag.Create(
            tagId,
            createdAt: clock.UtcNow,
            command.UserId,
            tagName,
            slug);
        await tagCommandRepository.AddAsync(tag, cancellationToken);

        var tagCreated = new TagCreated(
            Id: Guid.CreateVersion7(),
            OccurredAt: clock.UtcNow,
            tag.Id.Value,
            tag.UserId.Value,
            tag.Name.Value);
        await integrationEventOutbox.EnqueueAsync(tagCreated, cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new TagDto(
            tag.Id,
            tag.Name,
            tag.Slug,
            tag.CreatedAt);
    }
}
