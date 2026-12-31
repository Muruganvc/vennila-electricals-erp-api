namespace ERP.Application.Features.Commerce;

public sealed record SupplierPaymentRecord(
    long Id,
    string PaymentNumber,
    string? SupplierName,
    long? PurchaseId,
    string? InvoiceNumber,
    decimal Amount,
    string Method,
    string PaymentMethod,
    DateTimeOffset PaidAt,
    string? ReferenceNumber) : DocumentRecord
{
    public override IEnumerable<string?> SearchValues =>
    [
        Id.ToString(), PaymentNumber, SupplierName, PurchaseId?.ToString(), InvoiceNumber, Amount.ToString(),
        Method, PaymentMethod, PaidAt.ToString(), ReferenceNumber
    ];
}
