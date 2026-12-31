namespace ERP.Application.Features.Commerce;

public sealed record SalesReturnRequest(long SalesId, IReadOnlyList<ReturnLineInput> Lines);
