namespace ERP.Application.Features.Commerce;

public sealed record CreatePurchaseInvoiceRequest(long SupplierId, DateOnly InvoiceDate, string SupplierInvoiceNumber, IReadOnlyList<PurchaseLineInput> Lines, decimal PaidAmount, string PaymentMethod, string? Notes);
