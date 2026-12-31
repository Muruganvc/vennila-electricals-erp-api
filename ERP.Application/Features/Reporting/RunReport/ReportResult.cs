namespace ERP.Application.Features.Reporting;

public sealed record ReportResult(DateTimeOffset GeneratedAt, IReadOnlyList<ReportRow> Rows, IReadOnlyDictionary<string, decimal> Totals);
