using ERP.Application.Features.Reporting;
using FluentValidation;
using MediatR;

namespace ERP.Api.Endpoints;

public static class ReportingEndpoints
{
    public static IEndpointRouteBuilder MapReportingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/dashboard/summary", async (ISender sender, CancellationToken token) =>
            Results.Ok(await sender.Send(new DashboardSummaryQuery(), token)))
            .RequireAuthorization("permission:dashboard.read");
        endpoints.MapGet("/reports/{reportKey}", async (string reportKey, DateOnly from, DateOnly to, ISender sender, CancellationToken token) =>
        {
            try
            {
                var result = await sender.Send(new RunReportQuery(reportKey, from, to), token);
                return Results.Ok(result);
            }
            catch (ValidationException exception)
            {
                return ValidationProblemResults.ToProblem(exception);
            }
        }).RequireAuthorization("permission:reports.read");
        return endpoints;
    }
}
