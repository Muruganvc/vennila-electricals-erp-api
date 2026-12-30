using ERP.Application.Abstractions.Results;

namespace ERP.Api.Endpoints;

internal static class OperationResultHttpResults
{
    public static IResult ToHttpResult<T>(
        OperationResult<T> result,
        Func<T, IResult>? onSuccess = null)
    {
        if (result.IsSuccess)
            return onSuccess?.Invoke(result.Value!) ?? Results.Ok(result.Value);

        return result.FailureKind switch
        {
            OperationFailureKind.Validation => Results.ValidationProblem(
                result.Errors
                    .GroupBy(error => string.IsNullOrWhiteSpace(error.Field) ? "request" : error.Field)
                    .ToDictionary(group => group.Key, group => group.Select(error => error.Message).Distinct().ToArray())),
            OperationFailureKind.Forbidden => Results.Forbid(),
            _ => Results.Problem("The operation failed.", statusCode: StatusCodes.Status500InternalServerError)
        };
    }
}
