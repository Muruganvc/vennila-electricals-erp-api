using FluentValidation;

namespace ERP.Api.Endpoints;

internal static class ValidationProblemResults
{
    public static IResult ToProblem(ValidationException exception)
    {
        var errors = exception.Errors
            .GroupBy(error => string.IsNullOrWhiteSpace(error.PropertyName) ? "request" : error.PropertyName)
            .ToDictionary(group => group.Key, group => group.Select(error => error.ErrorMessage).Distinct().ToArray());
        if (errors.Count == 0)
            errors["request"] = [exception.Message];

        return Results.ValidationProblem(errors);
    }
}
