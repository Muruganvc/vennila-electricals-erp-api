namespace ERP.Application.Features.Commerce;

public sealed record PurchaseReturnRecord(
    long Id,
    string ReturnNumber,
    long PurchaseId,
    string? InvoiceNumber,
    DateOnly ReturnDate,
    decimal TotalAmount,
    string? Reason) : DocumentRecord
{
    public override IEnumerable<string?> SearchValues =>
        [Id.ToString(), ReturnNumber, PurchaseId.ToString(), InvoiceNumber, ReturnDate.ToString(), TotalAmount.ToString(), Reason];
}
