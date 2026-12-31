namespace ERP.Application.Abstractions.Results;

public interface IOperationResult<TSelf> where TSelf : IOperationResult<TSelf>
{
    /// <summary>Creates a validation-failure instance from the supplied errors.</summary>
    static abstract TSelf ValidationFailure(IEnumerable<OperationError> errors);
}
