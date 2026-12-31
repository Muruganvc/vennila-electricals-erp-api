namespace ERP.Application.Features.Reporting;

public sealed record RunReportQuery(string Key, DateOnly From, DateOnly To) : IRequest<OperationResult<ReportResult>>;
