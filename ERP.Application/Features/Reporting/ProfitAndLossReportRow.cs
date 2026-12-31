namespace ERP.Application.Features.Reporting;

public sealed record ProfitAndLossReportRow(
    string Period,
    decimal Sales,
    decimal SalesReturns,
    decimal Purchases,
    decimal PurchaseReturns,
    decimal Expenses,
    decimal GrossProfit,
    decimal NetProfit) : ReportRow
{
    public override IEnumerable<KeyValuePair<string, decimal>> NumericValues =>
    [
        new("sales", Sales),
        new("salesReturns", SalesReturns),
        new("purchases", Purchases),
        new("purchaseReturns", PurchaseReturns),
        new("expenses", Expenses),
        new("grossProfit", GrossProfit),
        new("netProfit", NetProfit)
    ];
}
