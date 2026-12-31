namespace ERP.Application.Features.Commerce;

public sealed record PurchaseInvoiceCreatedRecord(
    long Id,
    string InvoiceNumber,
    string SupplierInvoiceNumber,
    string SupplierName,
    DateOnly InvoiceDate,
    decimal Subtotal,
    decimal TaxAmount,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal BalanceAmount,
    string PaymentStatus);
