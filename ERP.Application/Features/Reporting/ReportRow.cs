namespace ERP.Application.Features.Reporting;

[JsonDerivedType(typeof(SalesReportRow))]
[JsonDerivedType(typeof(PurchaseReportRow))]
[JsonDerivedType(typeof(ProductSalesReportRow))]
[JsonDerivedType(typeof(CategorySalesReportRow))]
[JsonDerivedType(typeof(BrandSalesReportRow))]
[JsonDerivedType(typeof(StockReportRow))]
[JsonDerivedType(typeof(StockMovementReportRow))]
[JsonDerivedType(typeof(ProfitAndLossReportRow))]
[JsonDerivedType(typeof(GstReportRow))]
[JsonDerivedType(typeof(OutstandingReportRow))]
public abstract record ReportRow
{
    public abstract IEnumerable<KeyValuePair<string, decimal>> NumericValues { get; }
}
