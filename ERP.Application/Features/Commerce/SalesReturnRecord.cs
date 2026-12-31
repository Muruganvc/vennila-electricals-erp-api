namespace ERP.Application.Features.Commerce;

public sealed record SalesReturnRecord(
    long Id,
    string ReturnNumber,
    long SalesId,
    string? InvoiceNumber,
    DateOnly ReturnDate,
    decimal TotalAmount,
    string? Reason) : DocumentRecord
{
    public override IEnumerable<string?> SearchValues =>
        [Id.ToString(), ReturnNumber, SalesId.ToString(), InvoiceNumber, ReturnDate.ToString(), TotalAmount.ToString(), Reason];
}
