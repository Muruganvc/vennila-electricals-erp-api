namespace ERP.Application.Features.Commerce;

public sealed record SupplierPaymentRequest(long SupplierId, long PurchaseId, decimal Amount, string Method, DateOnly PaidAt);
