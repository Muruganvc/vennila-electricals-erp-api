namespace ERP.Application.Abstractions.Results;

public sealed record OperationError(string Field, string Message);
