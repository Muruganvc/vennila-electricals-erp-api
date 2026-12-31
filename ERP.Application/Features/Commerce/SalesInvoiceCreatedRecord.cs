namespace ERP.Application.Features.Commerce;

public sealed record SalesInvoiceCreatedRecord(
    long Id,
    string InvoiceNumber,
    string CustomerName,
    string SupplierName,
    string PartyName,
    DateOnly InvoiceDate,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxAmount,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal BalanceAmount,
    string PaymentStatus,
    string PaymentMethod,
    IReadOnlyList<SalesInvoiceLineRecord> Lines,
    string? CustomerPhone);
