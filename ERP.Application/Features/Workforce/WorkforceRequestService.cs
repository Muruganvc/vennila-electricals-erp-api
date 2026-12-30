using ERP.Application.Abstractions.Auditing;
using ERP.Application.Abstractions.Persistence;
using ERP.Application.Abstractions.Results;
using ERP.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ERP.Application.Features.Workforce;

/// <summary>An employee leave request and its review status.</summary>
public sealed record LeaveRequestResponse(
    long Id,
    long EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    long LeaveTypeId,
    string LeaveTypeName,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsHalfDay,
    string? HalfDayPart,
    string Reason,
    string Status,
    string? ReviewNote,
    DateTimeOffset CreatedAt);

/// <summary>An employee permission-time request and its review status.</summary>
public sealed record PermissionRequestResponse(
    long Id,
    long EmployeeId,
    string EmployeeCode,
    string EmployeeName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Reason,
    string Status,
    string? ReviewNote,
    DateTimeOffset CreatedAt);

/// <summary>Full-day or half-day leave request values.</summary>
public sealed record LeaveApplicationRequest(
    long LeaveTypeId,
    DateOnly StartDate,
    DateOnly EndDate,
    bool IsHalfDay,
    string? HalfDayPart,
    string Reason);

/// <summary>Start, end, and reason for permission time away.</summary>
public sealed record PermissionApplicationRequest(
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Reason);

/// <summary>Approval or rejection information for a request.</summary>
public sealed record RequestDecision(string Decision, string? Note);

public interface IWorkforceRequestService
{
    Task<OperationResult<IReadOnlyList<LeaveRequestResponse>>> GetLeaveRequestsAsync(bool mine, CancellationToken cancellationToken);
    Task<OperationResult<LeaveRequestResponse>> ApplyLeaveAsync(LeaveApplicationRequest request, CancellationToken cancellationToken);
    Task<OperationResult<LeaveRequestResponse?>> DecideLeaveAsync(long id, RequestDecision decision, CancellationToken cancellationToken);
    Task<OperationResult<bool>> CancelLeaveAsync(long id, CancellationToken cancellationToken);
    Task<OperationResult<IReadOnlyList<PermissionRequestResponse>>> GetPermissionRequestsAsync(bool mine, CancellationToken cancellationToken);
    Task<OperationResult<PermissionRequestResponse>> ApplyPermissionAsync(PermissionApplicationRequest request, CancellationToken cancellationToken);
    Task<OperationResult<PermissionRequestResponse?>> DecidePermissionAsync(long id, RequestDecision decision, CancellationToken cancellationToken);
    Task<OperationResult<bool>> CancelPermissionAsync(long id, CancellationToken cancellationToken);
}

public sealed class WorkforceRequestService(
    IUnitOfWork unitOfWork,
    ICurrentUserService currentUser) : IWorkforceRequestService
{
    public async Task<OperationResult<IReadOnlyList<LeaveRequestResponse>>> GetLeaveRequestsAsync(
        bool mine,
        CancellationToken cancellationToken)
    {
        var query =
            from request in unitOfWork.Repository<LeaveRequest>().Query()
            join employee in unitOfWork.Repository<Employee>().Query() on request.EmployeeId equals employee.Id
            join leaveType in unitOfWork.Repository<LeaveType>().Query() on request.LeaveTypeId equals leaveType.Id
            select new { request, employee.EmployeeCode, EmployeeName = employee.Name, LeaveTypeName = leaveType.Name };
        if (mine)
        {
            var linkedEmployee = await GetLinkedEmployeeAsync(cancellationToken);
            if (!linkedEmployee.IsSuccess)
                return OperationResult<IReadOnlyList<LeaveRequestResponse>>.FromFailure(linkedEmployee);
            query = query.Where(item => item.request.EmployeeId == linkedEmployee.Value!.Id);
        }
        var rows = await query.OrderByDescending(item => item.request.CreatedAt).ToListAsync(cancellationToken);
        return OperationResult<IReadOnlyList<LeaveRequestResponse>>.Success(
            rows.Select(item => ToResponse(item.request, item.EmployeeCode, item.EmployeeName, item.LeaveTypeName)).ToArray());
    }

    public async Task<OperationResult<LeaveRequestResponse>> ApplyLeaveAsync(
        LeaveApplicationRequest request,
        CancellationToken cancellationToken)
    {
        if (request.EndDate < request.StartDate)
            return OperationResult<LeaveRequestResponse>.ValidationFailure("The end date must be on or after the start date.");
        if (request.IsHalfDay && request.StartDate != request.EndDate)
            return OperationResult<LeaveRequestResponse>.ValidationFailure("A half-day leave must be for one day.");
        if (request.IsHalfDay && request.HalfDayPart is not ("Morning" or "Afternoon"))
            return OperationResult<LeaveRequestResponse>.ValidationFailure("Select Morning or Afternoon for a half-day leave.");
        if (!request.IsHalfDay && !string.IsNullOrWhiteSpace(request.HalfDayPart))
            return OperationResult<LeaveRequestResponse>.ValidationFailure("Half-day part is only valid for a half-day leave.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 1000)
            return OperationResult<LeaveRequestResponse>.ValidationFailure("Enter a leave reason of 1 to 1000 characters.");
        if (request.HalfDayPart is { Length: > 16 })
            return OperationResult<LeaveRequestResponse>.ValidationFailure("Leave details exceed their allowed length.");

        var linkedEmployee = await GetLinkedEmployeeAsync(cancellationToken);
        if (!linkedEmployee.IsSuccess)
            return OperationResult<LeaveRequestResponse>.FromFailure(linkedEmployee);
        var employee = linkedEmployee.Value!;
        var leaveType = await unitOfWork.Repository<LeaveType>().Query()
            .FirstOrDefaultAsync(item => item.Id == request.LeaveTypeId && item.IsActive, cancellationToken);
        if (leaveType is null)
            return OperationResult<LeaveRequestResponse>.ValidationFailure("Select an active leave type.");
        var overlaps = await unitOfWork.Repository<LeaveRequest>().Query()
            .AnyAsync(item => item.EmployeeId == employee.Id
                && (item.Status == "Pending" || item.Status == "Approved")
                && item.StartDate <= request.EndDate
                && item.EndDate >= request.StartDate
                && !(item.IsHalfDay && request.IsHalfDay
                    && item.StartDate == request.StartDate
                    && item.EndDate == request.EndDate
                    && item.HalfDayPart != request.HalfDayPart), cancellationToken);
        if (overlaps)
            return OperationResult<LeaveRequestResponse>.ValidationFailure("A pending or approved leave already overlaps these dates.");
        var entity = new LeaveRequest
        {
            EmployeeId = employee.Id,
            LeaveTypeId = leaveType.Id,
            StartDate = request.StartDate,
            EndDate = request.EndDate,
            IsHalfDay = request.IsHalfDay,
            HalfDayPart = request.IsHalfDay ? request.HalfDayPart : null,
            Reason = request.Reason.Trim()
        };
        await unitOfWork.Repository<LeaveRequest>().AddAsync(entity, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return OperationResult<LeaveRequestResponse>.Success(
            ToResponse(entity, employee.EmployeeCode, employee.Name, leaveType.Name));
    }

    public async Task<OperationResult<LeaveRequestResponse?>> DecideLeaveAsync(
        long id,
        RequestDecision decision,
        CancellationToken cancellationToken)
    {
        var decisionResult = ReadDecision(decision.Decision);
        if (!decisionResult.IsSuccess)
            return OperationResult<LeaveRequestResponse?>.FromFailure(decisionResult);
        var status = decisionResult.Value!;
        var repository = unitOfWork.Repository<LeaveRequest>();
        var request = await repository.Query(asNoTracking: false).FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null) return OperationResult<LeaveRequestResponse?>.Success(null);
        if (request.Status != "Pending")
            return OperationResult<LeaveRequestResponse?>.ValidationFailure("Only pending leave requests can be reviewed.");
        if (decision.Note is { Length: > 1000 })
            return OperationResult<LeaveRequestResponse?>.ValidationFailure("Review notes must be 1000 characters or fewer.");
        if (status == "Approved" && await repository.Query().AnyAsync(item => item.Id != id
                && item.EmployeeId == request.EmployeeId && item.Status == "Approved"
                && item.StartDate <= request.EndDate && item.EndDate >= request.StartDate
                && !(item.IsHalfDay && request.IsHalfDay
                    && item.StartDate == request.StartDate
                    && item.EndDate == request.EndDate
                    && item.HalfDayPart != request.HalfDayPart), cancellationToken))
            return OperationResult<LeaveRequestResponse?>.ValidationFailure("An approved leave already overlaps these dates.");
        request.Status = status;
        request.ReviewedBy = currentUser.UserId;
        request.ReviewedAt = DateTimeOffset.UtcNow;
        request.ReviewNote = string.IsNullOrWhiteSpace(decision.Note) ? null : decision.Note.Trim();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var row = await unitOfWork.Repository<LeaveRequest>().Query()
            .Where(item => item.Id == id)
            .Join(unitOfWork.Repository<Employee>().Query(), item => item.EmployeeId, employee => employee.Id,
                (item, employee) => new { item, employee.EmployeeCode, EmployeeName = employee.Name })
            .Join(unitOfWork.Repository<LeaveType>().Query(), item => item.item.LeaveTypeId, type => type.Id,
                (item, type) => new { item.item, item.EmployeeCode, item.EmployeeName, LeaveTypeName = type.Name })
            .FirstOrDefaultAsync(cancellationToken);
        return OperationResult<LeaveRequestResponse?>.Success(
            row is null ? null : ToResponse(row.item, row.EmployeeCode, row.EmployeeName, row.LeaveTypeName));
    }

    public async Task<OperationResult<bool>> CancelLeaveAsync(long id, CancellationToken cancellationToken)
    {
        var linkedEmployee = await GetLinkedEmployeeAsync(cancellationToken);
        if (!linkedEmployee.IsSuccess)
            return OperationResult<bool>.FromFailure(linkedEmployee);
        var employee = linkedEmployee.Value!;
        var request = await unitOfWork.Repository<LeaveRequest>().Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.Id == id && item.EmployeeId == employee.Id, cancellationToken);
        if (request is null) return OperationResult<bool>.Success(false);
        if (request.Status != "Pending")
            return OperationResult<bool>.ValidationFailure("Only pending leave requests can be cancelled.");
        request.Status = "Cancelled";
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return OperationResult<bool>.Success(true);
    }

    public async Task<OperationResult<IReadOnlyList<PermissionRequestResponse>>> GetPermissionRequestsAsync(
        bool mine,
        CancellationToken cancellationToken)
    {
        var query = from request in unitOfWork.Repository<PermissionRequest>().Query()
                    join employee in unitOfWork.Repository<Employee>().Query() on request.EmployeeId equals employee.Id
                    select new { request, employee.EmployeeCode, EmployeeName = employee.Name };
        if (mine)
        {
            var linkedEmployee = await GetLinkedEmployeeAsync(cancellationToken);
            if (!linkedEmployee.IsSuccess)
                return OperationResult<IReadOnlyList<PermissionRequestResponse>>.FromFailure(linkedEmployee);
            query = query.Where(item => item.request.EmployeeId == linkedEmployee.Value!.Id);
        }
        var rows = await query.OrderByDescending(item => item.request.CreatedAt).ToListAsync(cancellationToken);
        return OperationResult<IReadOnlyList<PermissionRequestResponse>>.Success(
            rows.Select(item => ToResponse(item.request, item.EmployeeCode, item.EmployeeName)).ToArray());
    }

    public async Task<OperationResult<PermissionRequestResponse>> ApplyPermissionAsync(
        PermissionApplicationRequest request,
        CancellationToken cancellationToken)
    {
        if (request.EndsAt <= request.StartsAt)
            return OperationResult<PermissionRequestResponse>.ValidationFailure("Permission end time must be after its start time.");
        if (request.StartsAt.Date != request.EndsAt.Date)
            return OperationResult<PermissionRequestResponse>.ValidationFailure("A permission request must start and end on the same calendar date.");
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Length > 1000)
            return OperationResult<PermissionRequestResponse>.ValidationFailure("Enter a permission reason of 1 to 1000 characters.");
        var linkedEmployee = await GetLinkedEmployeeAsync(cancellationToken);
        if (!linkedEmployee.IsSuccess)
            return OperationResult<PermissionRequestResponse>.FromFailure(linkedEmployee);
        var employee = linkedEmployee.Value!;
        var overlaps = await unitOfWork.Repository<PermissionRequest>().Query()
            .AnyAsync(item => item.EmployeeId == employee.Id
                && (item.Status == "Pending" || item.Status == "Approved")
                && item.StartsAt < request.EndsAt && item.EndsAt > request.StartsAt, cancellationToken);
        if (overlaps)
            return OperationResult<PermissionRequestResponse>.ValidationFailure(
                "A pending or approved permission request overlaps this time.");
        var entity = new PermissionRequest
        {
            EmployeeId = employee.Id,
            StartsAt = request.StartsAt,
            EndsAt = request.EndsAt,
            Reason = request.Reason.Trim()
        };
        await unitOfWork.Repository<PermissionRequest>().AddAsync(entity, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return OperationResult<PermissionRequestResponse>.Success(ToResponse(entity, employee.EmployeeCode, employee.Name));
    }

    public async Task<OperationResult<PermissionRequestResponse?>> DecidePermissionAsync(
        long id,
        RequestDecision decision,
        CancellationToken cancellationToken)
    {
        var repository = unitOfWork.Repository<PermissionRequest>();
        var request = await repository.Query(asNoTracking: false).FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (request is null) return OperationResult<PermissionRequestResponse?>.Success(null);
        if (request.Status != "Pending")
            return OperationResult<PermissionRequestResponse?>.ValidationFailure("Only pending permission requests can be reviewed.");
        if (decision.Note is { Length: > 1000 })
            return OperationResult<PermissionRequestResponse?>.ValidationFailure("Review notes must be 1000 characters or fewer.");
        var decisionResult = ReadDecision(decision.Decision);
        if (!decisionResult.IsSuccess)
            return OperationResult<PermissionRequestResponse?>.FromFailure(decisionResult);
        request.Status = decisionResult.Value!;
        request.ReviewedBy = currentUser.UserId;
        request.ReviewedAt = DateTimeOffset.UtcNow;
        request.ReviewNote = string.IsNullOrWhiteSpace(decision.Note) ? null : decision.Note.Trim();
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var row = await unitOfWork.Repository<PermissionRequest>().Query()
            .Where(item => item.Id == id)
            .Join(unitOfWork.Repository<Employee>().Query(), item => item.EmployeeId, employee => employee.Id,
                (item, employee) => new { item, employee.EmployeeCode, EmployeeName = employee.Name })
            .FirstOrDefaultAsync(cancellationToken);
        return OperationResult<PermissionRequestResponse?>.Success(
            row is null ? null : ToResponse(row.item, row.EmployeeCode, row.EmployeeName));
    }

    public async Task<OperationResult<bool>> CancelPermissionAsync(long id, CancellationToken cancellationToken)
    {
        var linkedEmployee = await GetLinkedEmployeeAsync(cancellationToken);
        if (!linkedEmployee.IsSuccess)
            return OperationResult<bool>.FromFailure(linkedEmployee);
        var employee = linkedEmployee.Value!;
        var request = await unitOfWork.Repository<PermissionRequest>().Query(asNoTracking: false)
            .FirstOrDefaultAsync(item => item.Id == id && item.EmployeeId == employee.Id, cancellationToken);
        if (request is null) return OperationResult<bool>.Success(false);
        if (request.Status != "Pending")
            return OperationResult<bool>.ValidationFailure("Only pending permission requests can be cancelled.");
        request.Status = "Cancelled";
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return OperationResult<bool>.Success(true);
    }

    private async Task<OperationResult<Employee>> GetLinkedEmployeeAsync(CancellationToken cancellationToken)
    {
        if (currentUser.UserId is not { } userId)
            return OperationResult<Employee>.Forbidden(
                "Link this login to an active employee record before using employee self-service.");
        var employee = await unitOfWork.Repository<Employee>().Query()
            .FirstOrDefaultAsync(item => item.UserId == userId && item.IsActive, cancellationToken);
        return employee is null
            ? OperationResult<Employee>.Forbidden(
                "Link this login to an active employee record before using employee self-service.")
            : OperationResult<Employee>.Success(employee);
    }

    private static OperationResult<string> ReadDecision(string decision) => decision.Trim().ToLowerInvariant() switch
    {
        "approve" or "approved" => OperationResult<string>.Success("Approved"),
        "reject" or "rejected" => OperationResult<string>.Success("Rejected"),
        _ => OperationResult<string>.ValidationFailure("Decision must be Approve or Reject.")
    };

    private static LeaveRequestResponse ToResponse(LeaveRequest request, string code, string name, string leaveTypeName) =>
        new(request.Id, request.EmployeeId, code, name, request.LeaveTypeId, leaveTypeName,
            request.StartDate, request.EndDate, request.IsHalfDay, request.HalfDayPart,
            request.Reason, request.Status, request.ReviewNote, request.CreatedAt);

    private static PermissionRequestResponse ToResponse(PermissionRequest request, string code, string name) =>
        new(request.Id, request.EmployeeId, code, name, request.StartsAt, request.EndsAt,
            request.Reason, request.Status, request.ReviewNote, request.CreatedAt);
}
