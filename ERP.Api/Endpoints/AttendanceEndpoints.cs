using ERP.Application.Features.Attendance;
using FluentValidation;

namespace ERP.Api.Endpoints;

public static class AttendanceEndpoints
{
    public static IEndpointRouteBuilder MapAttendanceEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var attendance = endpoints.MapGroup("/attendance");
        attendance.MapGet("", async (DateOnly date, IAttendanceService service, CancellationToken token) =>
                Results.Ok(await service.GetAttendanceAsync(date, token)))
            .WithName("ListEmployeeAttendance")
            .WithSummary("List attendance for a business date")
            .RequireAuthorization("permission:attendance.read");
        attendance.MapGet("/mine", async (DateOnly from, DateOnly to, IAttendanceService service, CancellationToken token) =>
                await SelfService(() => service.GetMyAttendanceAsync(from, to, token)))
            .WithName("ListMyAttendance")
            .WithSummary("List the current employee's attendance history")
            .RequireAuthorization("permission:attendance.self");
        attendance.MapGet("/mine/today", async (IAttendanceService service, CancellationToken token) =>
                await SelfService(() => service.GetMyTodayAsync(token)))
            .WithName("GetMyTodayAttendance")
            .WithSummary("Get the current employee's attendance for today")
            .RequireAuthorization("permission:attendance.self");
        attendance.MapPost("/check-in", async (IAttendanceService service, CancellationToken token) =>
                await SelfService(() => service.CheckInAsync(token)))
            .WithName("CheckInEmployee")
            .WithSummary("Record the current employee's check-in")
            .RequireAuthorization("permission:attendance.self");
        attendance.MapPost("/check-out", async (IAttendanceService service, CancellationToken token) =>
                await SelfService(() => service.CheckOutAsync(token)))
            .WithName("CheckOutEmployee")
            .WithSummary("Record the current employee's check-out")
            .RequireAuthorization("permission:attendance.self");
        attendance.MapPut("/manual", async (ManualAttendanceRequest request, IAttendanceService service, CancellationToken token) =>
                await Validated(() => service.MarkAttendanceAsync(request, token)))
            .WithName("MarkEmployeeAttendance")
            .WithSummary("Create or update an employee's manual attendance record")
            .RequireAuthorization("permission:attendance.mark");
        attendance.MapGet("/settings", async (IAttendanceService service, CancellationToken token) =>
                Results.Ok(await service.GetSettingsAsync(token)))
            .WithName("GetAttendanceSettings")
            .WithSummary("Get attendance timezone and working days")
            .RequireAuthorization(policy => policy.RequireAssertion(context =>
                context.User.IsInRole("Super Admin")
                || context.User.HasClaim("permission", "attendance.settings")
                || context.User.HasClaim("permission", "attendance.self")
                || context.User.HasClaim("permission", "attendance.mark")
                || context.User.HasClaim("permission", "permission-time.apply")));
        attendance.MapPut("/settings", async (AttendanceSettingsRequest request, IAttendanceService service, CancellationToken token) =>
                await Validated(() => service.UpdateSettingsAsync(request, token)))
            .WithName("UpdateAttendanceSettings")
            .WithSummary("Update attendance timezone and working days")
            .RequireAuthorization("permission:attendance.settings");

        var leave = endpoints.MapGroup("/leave-requests");
        leave.MapGet("", async (IAttendanceService service, CancellationToken token) =>
                Results.Ok(await service.GetLeaveRequestsAsync(false, token)))
            .WithName("ListLeaveRequests")
            .WithSummary("List all employee leave requests")
            .RequireAuthorization("permission:leave.read");
        leave.MapGet("/mine", async (IAttendanceService service, CancellationToken token) =>
                await SelfService(() => service.GetLeaveRequestsAsync(true, token)))
            .WithName("ListMyLeaveRequests")
            .WithSummary("List the current employee's leave requests")
            .RequireAuthorization("permission:leave.apply");
        leave.MapPost("", async (LeaveApplicationRequest request, IAttendanceService service, CancellationToken token) =>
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
        leave.MapPost("/{id:long}/decision", async (long id, RequestDecision decision, IAttendanceService service, CancellationToken token) =>
                await Validated(() => service.DecideLeaveAsync(id, decision, token)))
            .WithName("DecideLeaveRequest")
            .WithSummary("Approve or reject a pending leave request")
            .RequireAuthorization("permission:leave.approve");
        leave.MapDelete("/{id:long}", async (long id, IAttendanceService service, CancellationToken token) =>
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
        permission.MapGet("", async (IAttendanceService service, CancellationToken token) =>
                Results.Ok(await service.GetPermissionRequestsAsync(false, token)))
            .WithName("ListPermissionRequests")
            .WithSummary("List all employee permission-time requests")
            .RequireAuthorization("permission:permission-time.read");
        permission.MapGet("/mine", async (IAttendanceService service, CancellationToken token) =>
                await SelfService(() => service.GetPermissionRequestsAsync(true, token)))
            .WithName("ListMyPermissionRequests")
            .WithSummary("List the current employee's permission-time requests")
            .RequireAuthorization("permission:permission-time.apply");
        permission.MapPost("", async (PermissionApplicationRequest request, IAttendanceService service, CancellationToken token) =>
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
        permission.MapPost("/{id:long}/decision", async (long id, RequestDecision decision, IAttendanceService service, CancellationToken token) =>
                await Validated(() => service.DecidePermissionAsync(id, decision, token)))
            .WithName("DecidePermissionRequest")
            .WithSummary("Approve or reject a pending permission-time request")
            .RequireAuthorization("permission:permission-time.approve");
        permission.MapDelete("/{id:long}", async (long id, IAttendanceService service, CancellationToken token) =>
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
