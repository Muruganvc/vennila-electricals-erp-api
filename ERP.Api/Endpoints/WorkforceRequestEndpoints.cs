using ERP.Application.Features.Workforce;
using FluentValidation;

namespace ERP.Api.Endpoints;

public static class WorkforceRequestEndpoints
{
    public static IEndpointRouteBuilder MapWorkforceRequestEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var leave = endpoints.MapGroup("/leave-requests");
        leave.MapGet("", async (IWorkforceRequestService service, CancellationToken token) =>
                Results.Ok(await service.GetLeaveRequestsAsync(false, token)))
            .WithName("ListLeaveRequests")
            .WithSummary("List all employee leave requests")
            .RequireAuthorization("permission:leave.read");
        leave.MapGet("/mine", async (IWorkforceRequestService service, CancellationToken token) =>
                await SelfService(() => service.GetLeaveRequestsAsync(true, token)))
            .WithName("ListMyLeaveRequests")
            .WithSummary("List the current employee's leave requests")
            .RequireAuthorization("permission:leave.apply");
        leave.MapPost("", async (LeaveApplicationRequest request, IWorkforceRequestService service, CancellationToken token) =>
        {
            try
            {
                var response = await service.ApplyLeaveAsync(request, token);
                return Results.Created("/api/leave-requests", response);
            }
            catch (ValidationException exception) { return ValidationProblemResults.ToProblem(exception); }
            catch (EmployeeNotLinkedException) { return Results.Forbid(); }
        }).WithName("ApplyForLeave")
            .WithSummary("Apply for full-day or half-day leave")
            .RequireAuthorization("permission:leave.apply");
        leave.MapPost("/{id:long}/decision", async (long id, RequestDecision decision, IWorkforceRequestService service, CancellationToken token) =>
                await Validated(() => service.DecideLeaveAsync(id, decision, token)))
            .WithName("DecideLeaveRequest")
            .WithSummary("Approve or reject a pending leave request")
            .RequireAuthorization("permission:leave.approve");
        leave.MapDelete("/{id:long}", async (long id, IWorkforceRequestService service, CancellationToken token) =>
        {
            try
            {
                return await service.CancelLeaveAsync(id, token) ? Results.NoContent() : Results.NotFound();
            }
            catch (ValidationException exception) { return ValidationProblemResults.ToProblem(exception); }
            catch (EmployeeNotLinkedException) { return Results.Forbid(); }
        }).WithName("CancelLeaveRequest")
            .WithSummary("Cancel the current employee's pending leave request")
            .RequireAuthorization("permission:leave.apply");

        var permission = endpoints.MapGroup("/permission-requests");
        permission.MapGet("", async (IWorkforceRequestService service, CancellationToken token) =>
                Results.Ok(await service.GetPermissionRequestsAsync(false, token)))
            .WithName("ListPermissionRequests")
            .WithSummary("List all employee permission-time requests")
            .RequireAuthorization("permission:permission-time.read");
        permission.MapGet("/mine", async (IWorkforceRequestService service, CancellationToken token) =>
                await SelfService(() => service.GetPermissionRequestsAsync(true, token)))
            .WithName("ListMyPermissionRequests")
            .WithSummary("List the current employee's permission-time requests")
            .RequireAuthorization("permission:permission-time.apply");
        permission.MapPost("", async (PermissionApplicationRequest request, IWorkforceRequestService service, CancellationToken token) =>
        {
            try
            {
                var response = await service.ApplyPermissionAsync(request, token);
                return Results.Created("/api/permission-requests", response);
            }
            catch (ValidationException exception) { return ValidationProblemResults.ToProblem(exception); }
            catch (EmployeeNotLinkedException) { return Results.Forbid(); }
        }).WithName("ApplyForPermissionTime")
            .WithSummary("Request permission time away from work")
            .RequireAuthorization("permission:permission-time.apply");
        permission.MapPost("/{id:long}/decision", async (long id, RequestDecision decision, IWorkforceRequestService service, CancellationToken token) =>
                await Validated(() => service.DecidePermissionAsync(id, decision, token)))
            .WithName("DecidePermissionRequest")
            .WithSummary("Approve or reject a pending permission-time request")
            .RequireAuthorization("permission:permission-time.approve");
        permission.MapDelete("/{id:long}", async (long id, IWorkforceRequestService service, CancellationToken token) =>
        {
            try
            {
                return await service.CancelPermissionAsync(id, token) ? Results.NoContent() : Results.NotFound();
            }
            catch (ValidationException exception) { return ValidationProblemResults.ToProblem(exception); }
            catch (EmployeeNotLinkedException) { return Results.Forbid(); }
        }).WithName("CancelPermissionRequest")
            .WithSummary("Cancel the current employee's pending permission-time request")
            .RequireAuthorization("permission:permission-time.apply");

        return endpoints;
    }

    private static async Task<IResult> SelfService<T>(Func<Task<T>> operation)
    {
        try { return Results.Ok(await operation()); }
        catch (ValidationException exception) { return ValidationProblemResults.ToProblem(exception); }
        catch (EmployeeNotLinkedException) { return Results.Forbid(); }
    }

    private static async Task<IResult> Validated<T>(Func<Task<T>> operation)
    {
        try
        {
            var result = await operation();
            return Results.Ok(result);
        }
        catch (ValidationException exception) { return ValidationProblemResults.ToProblem(exception); }
    }
}
