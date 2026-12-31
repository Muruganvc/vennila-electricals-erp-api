namespace ERP.Application.Features.Reporting;

public sealed record OutstandingReportRow(
    string? PartyName,
    string? InvoiceNumber,
    DateOnly InvoiceDate,
    DateOnly DueDate,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal BalanceAmount) : ReportRow
{
    public override IEnumerable<KeyValuePair<string, decimal>> NumericValues =>
    [
        new("totalAmount", TotalAmount),
        new("paidAmount", PaidAmount),
        new("balanceAmount", BalanceAmount)
    ];
}
