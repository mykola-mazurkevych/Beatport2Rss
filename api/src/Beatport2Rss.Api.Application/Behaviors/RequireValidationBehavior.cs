using Beatport2Rss.Common.FluentResults.Errors;
using Beatport2Rss.Common.FluentResults.Extensions;
using Beatport2Rss.Common.Validation.Extensions;

using FluentResults;

using FluentValidation;

using Mediator;

namespace Beatport2Rss.Api.Application.Behaviors;

internal abstract class RequireValidationBehavior<TMessage, TResult>(IValidator<TMessage> validator)
    where TMessage : IMessage
    where TResult : Result
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResult> next,
        CancellationToken cancellationToken)
    {
        var context = new ValidationContext<TMessage>(message);
        var validationResult = await validator.ValidateAsync(context, cancellationToken);

        return validationResult.IsValid
            ? await next(message, cancellationToken)
            : (TResult)Result.Validation(ErrorMessages.Validation, validationResult.Errors.ToMetadata());
    }
}

internal abstract class RequireValidationBehavior<TMessage, TResult, TResponse>(IValidator<TMessage> validator)
    where TMessage : IMessage
    where TResult : Result<TResponse>
{
    public async ValueTask<TResult> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResult> next,
        CancellationToken cancellationToken)
    {
        var context = new ValidationContext<TMessage>(message);
        var validationResult = await validator.ValidateAsync(context, cancellationToken);

        return validationResult.IsValid
            ? await next(message, cancellationToken)
            : (TResult)Result.Fail<TResponse>(
                new ValidationError(ErrorMessages.Validation)
                    .WithMetadata(validationResult.Errors.ToMetadata()));
    }
}

#pragma warning disable SA1204 // Static elements should appear before instance elements

file static class ErrorMessages
{
    public const string Validation = "One or more validation errors occured.";
}
