namespace ERP.Application.Features.Commerce;

public sealed record PurchaseReturnRequest(long PurchaseId, IReadOnlyList<ReturnLineInput> Lines);
