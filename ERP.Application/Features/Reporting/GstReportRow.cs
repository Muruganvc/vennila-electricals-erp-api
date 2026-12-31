namespace ERP.Application.Features.Reporting;

public sealed record GstReportRow(
    string HsnCode,
    decimal TaxableValue,
    decimal Cgst,
    decimal Sgst,
    decimal Igst,
    decimal TotalTax) : ReportRow
{
    public override IEnumerable<KeyValuePair<string, decimal>> NumericValues =>
    [
        new("taxableValue", TaxableValue),
        new("cgst", Cgst),
        new("sgst", Sgst),
        new("igst", Igst),
        new("totalTax", TotalTax)
    ];
}
