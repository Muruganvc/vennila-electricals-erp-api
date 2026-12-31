namespace ERP.Application.Features.Reporting;

public sealed record MonthlySalesPurchasesChart(
    IReadOnlyList<string> Labels,
    IReadOnlyList<decimal> Sales,
    IReadOnlyList<decimal> Purchases);
