namespace ERP.Application.Features.Reporting;

public sealed record StockReportRow(
    long Id,
    long ProductId,
    string ProductCode,
    string ProductName,
    string CategoryName,
    string BrandName,
    decimal CurrentStock,
    decimal MinimumStock,
    decimal StockValue) : ReportRow
{
    public override IEnumerable<KeyValuePair<string, decimal>> NumericValues =>
    [
        new("currentStock", CurrentStock),
        new("minimumStock", MinimumStock),
        new("stockValue", StockValue)
    ];
}
