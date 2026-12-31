namespace ERP.Application.Features.Reporting;

public sealed record StockMovementReportRow(
    long Id,
    DateTimeOffset OccurredAt,
    string ProductName,
    string MovementType,
    decimal QuantityIn,
    decimal QuantityOut,
    decimal BalanceAfter,
    string Reference) : ReportRow
{
    public override IEnumerable<KeyValuePair<string, decimal>> NumericValues =>
    [
        new("quantityIn", QuantityIn),
        new("quantityOut", QuantityOut),
        new("balanceAfter", BalanceAfter)
    ];
}
