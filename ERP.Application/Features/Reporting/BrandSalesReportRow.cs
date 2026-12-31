namespace ERP.Application.Features.Reporting;

public sealed record BrandSalesReportRow(
    string BrandName,
    int InvoiceCount,
    decimal QuantitySold,
    decimal Revenue) : ReportRow
{
    public override IEnumerable<KeyValuePair<string, decimal>> NumericValues =>
    [
        new("invoiceCount", InvoiceCount),
        new("quantitySold", QuantitySold),
        new("revenue", Revenue)
    ];
}
