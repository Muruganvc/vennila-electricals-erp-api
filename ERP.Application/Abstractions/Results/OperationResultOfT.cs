namespace ERP.Application.Abstractions.Results;

public sealed record OperationResult<T>(
    bool IsSuccess,
    T? Value,
    OperationFailureKind? FailureKind,
    IReadOnlyList<OperationError> Errors) : IOperationResult, IOperationResult<OperationResult<T>>
{
    /// <summary>Creates a successful result containing the supplied value.</summary>
    public static OperationResult<T> Success(T? value) =>
        new(true, value, null, []);

    /// <summary>Creates a validation failure for a single field.</summary>
    public static OperationResult<T> ValidationFailure(string message, string field = "request") =>
        ValidationFailure([new OperationError(field, message)]);

    /// <summary>Creates a validation failure containing the supplied errors.</summary>
    public static OperationResult<T> ValidationFailure(IEnumerable<OperationError> errors) =>
        new(false, default, OperationFailureKind.Validation, errors.ToArray());

    /// <summary>Creates a forbidden result with the supplied explanation.</summary>
    public static OperationResult<T> Forbidden(string message) =>
        new(false, default, OperationFailureKind.Forbidden, [new OperationError("request", message)]);

    /// <summary>Copies the failure details from another result into a result with this value type.</summary>
    public static OperationResult<T> FromFailure<TSource>(OperationResult<TSource> source) =>
        new(false, default, source.FailureKind, source.Errors);
}
