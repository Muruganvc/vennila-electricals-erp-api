namespace ERP.Application.Features.Reporting;

public sealed record PurchaseReportRow(
    long Id,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    string SupplierName,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal BalanceAmount,
    string PaymentStatus) : ReportRow
{
    public override IEnumerable<KeyValuePair<string, decimal>> NumericValues =>
    [
        new("totalAmount", TotalAmount),
        new("paidAmount", PaidAmount),
        new("balanceAmount", BalanceAmount)
    ];
}
