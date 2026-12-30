using FluentValidation;
using ERP.Application.Abstractions.Results;
using MediatR;

namespace ERP.Application.Behaviors;

public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, OperationResult<TResponse>>
    where TRequest : notnull
{
    public async Task<OperationResult<TResponse>> Handle(
        TRequest request,
        RequestHandlerDelegate<OperationResult<TResponse>> next,
        CancellationToken cancellationToken)
    {
        var failures = new List<OperationError>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(request, cancellationToken);
            failures.AddRange(result.Errors.Select(error => new OperationError(
                string.IsNullOrWhiteSpace(error.PropertyName) ? "request" : error.PropertyName,
                error.ErrorMessage)));
        }

        if (failures.Count != 0)
            return OperationResult<TResponse>.ValidationFailure(failures);

        return await next();
    }
}
