namespace ERP.Application.Features.Reporting;

public sealed record SalesReportRow(
    long Id,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    string CustomerName,
    string CategoryName,
    string BrandName,
    decimal GstAmount,
    decimal Amount,
    decimal TotalAmount,
    string PaymentStatus) : ReportRow
{
    public override IEnumerable<KeyValuePair<string, decimal>> NumericValues =>
    [
        new("gstAmount", GstAmount),
        new("amount", Amount),
        new("totalAmount", TotalAmount)
    ];
}
