namespace ERP.Application.Features.Reporting;

public sealed record ProductSalesReportRow(
    string ProductCode,
    string ProductName,
    decimal QuantitySold,
    decimal Revenue,
    decimal? GrossProfit) : ReportRow
{
    public override IEnumerable<KeyValuePair<string, decimal>> NumericValues
    {
        get
        {
            yield return new("quantitySold", QuantitySold);
            yield return new("revenue", Revenue);
            if (GrossProfit is { } grossProfit)
                yield return new("grossProfit", grossProfit);
        }
    }
}
