using ERP.Application.Features.Workforce;

namespace ERP.Api.Endpoints;

public static class WorkforceRequestEndpoints
{
    public static IEndpointRouteBuilder MapWorkforceRequestEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var leave = endpoints.MapGroup("/leave-requests");
        leave.MapGet("", async (IWorkforceRequestService service, CancellationToken token) =>
                OperationResultHttpResults.ToHttpResult(await service.GetLeaveRequestsAsync(false, token)))
            .WithName("ListLeaveRequests")
            .WithSummary("List all employee leave requests")
            .RequireAuthorization("permission:leave.read");
        leave.MapGet("/mine", async (IWorkforceRequestService service, CancellationToken token) =>
                OperationResultHttpResults.ToHttpResult(await service.GetLeaveRequestsAsync(true, token)))
            .WithName("ListMyLeaveRequests")
            .WithSummary("List the current employee's leave requests")
            .RequireAuthorization("permission:leave.apply");
        leave.MapPost("", async (LeaveApplicationRequest request, IWorkforceRequestService service, CancellationToken token) =>
                OperationResultHttpResults.ToHttpResult(
                    await service.ApplyLeaveAsync(request, token),
                    response => Results.Created("/api/leave-requests", response)))
            .WithName("ApplyForLeave")
            .WithSummary("Apply for full-day or half-day leave")
            .RequireAuthorization("permission:leave.apply");
        leave.MapPost("/{id:long}/decision", async (long id, RequestDecision decision, IWorkforceRequestService service, CancellationToken token) =>
                OperationResultHttpResults.ToHttpResult(
                    await service.DecideLeaveAsync(id, decision, token),
                    response => response is null ? Results.NotFound() : Results.Ok(response)))
            .WithName("DecideLeaveRequest")
            .WithSummary("Approve or reject a pending leave request")
            .RequireAuthorization("permission:leave.approve");
        leave.MapDelete("/{id:long}", async (long id, IWorkforceRequestService service, CancellationToken token) =>
                OperationResultHttpResults.ToHttpResult(
                    await service.CancelLeaveAsync(id, token),
                    cancelled => cancelled ? Results.NoContent() : Results.NotFound()))
            .WithName("CancelLeaveRequest")
            .WithSummary("Cancel the current employee's pending leave request")
            .RequireAuthorization("permission:leave.apply");

        var permission = endpoints.MapGroup("/permission-requests");
        permission.MapGet("", async (IWorkforceRequestService service, CancellationToken token) =>
                OperationResultHttpResults.ToHttpResult(await service.GetPermissionRequestsAsync(false, token)))
            .WithName("ListPermissionRequests")
            .WithSummary("List all employee permission-time requests")
            .RequireAuthorization("permission:permission-time.read");
        permission.MapGet("/mine", async (IWorkforceRequestService service, CancellationToken token) =>
                OperationResultHttpResults.ToHttpResult(await service.GetPermissionRequestsAsync(true, token)))
            .WithName("ListMyPermissionRequests")
            .WithSummary("List the current employee's permission-time requests")
            .RequireAuthorization("permission:permission-time.apply");
        permission.MapPost("", async (PermissionApplicationRequest request, IWorkforceRequestService service, CancellationToken token) =>
                OperationResultHttpResults.ToHttpResult(
                    await service.ApplyPermissionAsync(request, token),
                    response => Results.Created("/api/permission-requests", response)))
            .WithName("ApplyForPermissionTime")
            .WithSummary("Request permission time away from work")
            .RequireAuthorization("permission:permission-time.apply");
        permission.MapPost("/{id:long}/decision", async (long id, RequestDecision decision, IWorkforceRequestService service, CancellationToken token) =>
                OperationResultHttpResults.ToHttpResult(
                    await service.DecidePermissionAsync(id, decision, token),
                    response => response is null ? Results.NotFound() : Results.Ok(response)))
            .WithName("DecidePermissionRequest")
            .WithSummary("Approve or reject a pending permission-time request")
            .RequireAuthorization("permission:permission-time.approve");
        permission.MapDelete("/{id:long}", async (long id, IWorkforceRequestService service, CancellationToken token) =>
                OperationResultHttpResults.ToHttpResult(
                    await service.CancelPermissionAsync(id, token),
                    cancelled => cancelled ? Results.NoContent() : Results.NotFound()))
            .WithName("CancelPermissionRequest")
            .WithSummary("Cancel the current employee's pending permission-time request")
            .RequireAuthorization("permission:permission-time.apply");

        return endpoints;
    }
}
