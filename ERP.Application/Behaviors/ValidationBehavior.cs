namespace ERP.Application.Behaviors;

public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IOperationResult<TResponse>
{
    /// <summary>Validates a request before invoking its next pipeline handler.</summary>
    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        List<OperationError> failures = [];
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(request, cancellationToken);
            failures.AddRange(result.Errors.Select(error => new OperationError(
                string.IsNullOrWhiteSpace(error.PropertyName) ? "request" : error.PropertyName,
                error.ErrorMessage)));
        }

        if (failures.Count != 0)
            return TResponse.ValidationFailure(failures);

        return await next();
    }
}
