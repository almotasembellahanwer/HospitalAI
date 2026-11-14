using FluentValidation;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Shared.Infrastructure.Cqrs;

/// <summary>
/// Runs every FluentValidation validator for a request before its handler.
/// Validation failure short-circuits to <see cref="ErrorType.Validation"/>; the handler is never called.
/// </summary>
internal static class RequestValidation
{
    public static async Task<Error?> ValidateAsync<TRequest>(
        IEnumerable<IValidator<TRequest>> validators, TRequest request, CancellationToken cancellationToken)
    {
        var failures = new List<FluentValidation.Results.ValidationFailure>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(request, cancellationToken).ConfigureAwait(false);
            failures.AddRange(result.Errors);
        }

        if (failures.Count == 0) return null;

        return Error.Validation(failures
            .GroupBy(f => f.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct().ToArray()));
    }
}

internal sealed class ValidatingCommandHandler<TCommand>(
    ICommandHandler<TCommand> inner, IEnumerable<IValidator<TCommand>> validators)
    : ICommandHandler<TCommand>
    where TCommand : ICommand
{
    public async Task<Result> Handle(TCommand command, CancellationToken cancellationToken) =>
        await RequestValidation.ValidateAsync(validators, command, cancellationToken).ConfigureAwait(false) is { } error
            ? error
            : await inner.Handle(command, cancellationToken).ConfigureAwait(false);
}

internal sealed class ValidatingCommandHandler<TCommand, TResult>(
    ICommandHandler<TCommand, TResult> inner, IEnumerable<IValidator<TCommand>> validators)
    : ICommandHandler<TCommand, TResult>
    where TCommand : ICommand<TResult>
{
    public async Task<Result<TResult>> Handle(TCommand command, CancellationToken cancellationToken) =>
        await RequestValidation.ValidateAsync(validators, command, cancellationToken).ConfigureAwait(false) is { } error
            ? error
            : await inner.Handle(command, cancellationToken).ConfigureAwait(false);
}

internal sealed class ValidatingQueryHandler<TQuery, TResult>(
    IQueryHandler<TQuery, TResult> inner, IEnumerable<IValidator<TQuery>> validators)
    : IQueryHandler<TQuery, TResult>
    where TQuery : IQuery<TResult>
{
    public async Task<Result<TResult>> Handle(TQuery query, CancellationToken cancellationToken) =>
        await RequestValidation.ValidateAsync(validators, query, cancellationToken).ConfigureAwait(false) is { } error
            ? error
            : await inner.Handle(query, cancellationToken).ConfigureAwait(false);
}
