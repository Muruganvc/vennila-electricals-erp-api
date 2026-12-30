namespace ERP.Application.Abstractions.Results;

public enum OperationFailureKind
{
    Validation,
    Forbidden
}

public sealed record OperationError(string Field, string Message);

public interface IOperationResult
{
    bool IsSuccess { get; }
}

public interface IOperationResult<TSelf> where TSelf : IOperationResult<TSelf>
{
    static abstract TSelf ValidationFailure(IEnumerable<OperationError> errors);
}

public sealed record OperationResult<T>(
    bool IsSuccess,
    T? Value,
    OperationFailureKind? FailureKind,
    IReadOnlyList<OperationError> Errors) : IOperationResult, IOperationResult<OperationResult<T>>
{
    public static OperationResult<T> Success(T? value) =>
        new(true, value, null, []);

    public static OperationResult<T> ValidationFailure(string message, string field = "request") =>
        ValidationFailure([new OperationError(field, message)]);

    public static OperationResult<T> ValidationFailure(IEnumerable<OperationError> errors) =>
        new(false, default, OperationFailureKind.Validation, errors.ToArray());

    public static OperationResult<T> Forbidden(string message) =>
        new(false, default, OperationFailureKind.Forbidden, [new OperationError("request", message)]);

    public static OperationResult<T> FromFailure<TSource>(OperationResult<TSource> source) =>
        new(false, default, source.FailureKind, source.Errors);
}
