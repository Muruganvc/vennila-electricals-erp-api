using ERP.Application.Features.Reporting;
using MediatR;

namespace ERP.Api.Endpoints;

public static class ReportingEndpoints
{
    public static IEndpointRouteBuilder MapReportingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/dashboard/summary", async (ISender sender, CancellationToken token) =>
            OperationResultHttpResults.ToHttpResult(await sender.Send(new DashboardSummaryQuery(), token)))
            .RequireAuthorization("permission:dashboard.read");
        endpoints.MapGet("/reports/{reportKey}", async (string reportKey, DateOnly from, DateOnly to, ISender sender, CancellationToken token) =>
                OperationResultHttpResults.ToHttpResult(
                    await sender.Send(new RunReportQuery(reportKey, from, to), token)))
            .RequireAuthorization("permission:reports.read");
        return endpoints;
    }
}
