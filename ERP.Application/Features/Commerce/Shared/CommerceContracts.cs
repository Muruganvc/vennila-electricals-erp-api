namespace ERP.Application.Features.Commerce;

public sealed record ReturnLineInput(long ProductId, decimal Quantity, string Reason);
