namespace ERP.Application.Features.Commerce;

public sealed record CustomerPaymentRecord(
    long Id,
    string PaymentNumber,
    string? CustomerName,
    long? SalesId,
    string? InvoiceNumber,
    decimal Amount,
    string Method,
    string PaymentMethod,
    DateTimeOffset PaidAt,
    string? ReferenceNumber) : DocumentRecord
{
    public override IEnumerable<string?> SearchValues =>
    [
        Id.ToString(), PaymentNumber, CustomerName, SalesId?.ToString(), InvoiceNumber, Amount.ToString(),
        Method, PaymentMethod, PaidAt.ToString(), ReferenceNumber
    ];
}
